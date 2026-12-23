using Backend.Models;
using Backend.Models.DeskApi;
using Backend.Database;
using Backend.Clients;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services;

public class DeskService
{
    private readonly ILogger<DeskService> _logger;
    private readonly AppDbContext _dbContext;
    private readonly DeskClient _deskClient;

    public DeskService(
        ILogger<DeskService> logger,
        AppDbContext dbContext,
        DeskClient deskClient)
    {
        _logger = logger;
        _dbContext = dbContext;
        _deskClient = deskClient;
    }

    public async Task<bool> ProcessDetectionAsync(string email, string state)
    {
        var employee = await _dbContext.Employees
            .Include(e => e.Desk)
            .Include(e => e.WorksIn)
                .ThenInclude(w => w.Department)
                    .ThenInclude(d => d.Desks)
            .FirstOrDefaultAsync(e => e.Email == email);

        if (employee == null)
        {
            _logger.LogWarning("No user found with email '{Email}'!", email);
            return false;
        }

        if (employee.Role.Equals("cleaner", StringComparison.InvariantCultureIgnoreCase))
        {
            var departments = employee.WorksIn
                .Select(w => w.Department)
                .Where(d => d != null)
                .ToList();

            if (departments.Count == 0)
            {
                _logger.LogWarning("Cleaner '{Email}' has no assigned departments.", email);
                return false;
            }

            var allDesks = departments
                .SelectMany(d => d.Desks)
                .Where(d => !string.IsNullOrWhiteSpace(d.ExternalDeskId))
                .ToList();

            if (allDesks.Count == 0)
            {
                _logger.LogWarning("No external desks found in departments assigned to cleaner '{Email}'.", email);
                return false;
            }

            var allSucceeded = true;
            foreach (var d in allDesks)
            {
                var targetHeight = state == "entered" ? d.PreferredHeight : d.CompanyHeight;
                var moved = await _deskClient.SetDeskPositionAsync(d.ExternalDeskId, (int)targetHeight);
                if (moved) continue;
                _logger.LogWarning("Failed to move desk '{DeskId}' for cleaner.", d.Id);
                allSucceeded = false;
            }

            _logger.LogInformation("Lifted all desks in assigned departments for cleaner '{Email}'.", email);
            return allSucceeded;
        }

        var desk = employee.Desk;
        if (desk == null)
        {
            _logger.LogWarning("No desk is assigned to user '{User}'.", email);
            return false;
        }

        if (string.IsNullOrWhiteSpace(desk.ExternalDeskId))
        {
            _logger.LogWarning("Desk '{DeskId}' has no external API ID.", desk.Id);
            return false;
        }

        var height = state == "entered"
            ? desk.PreferredHeight
            : desk.CompanyHeight;

        var movedSingle = await _deskClient.SetDeskPositionAsync(
            desk.ExternalDeskId,
            (int)height);

        if (!movedSingle)
        {
            _logger.LogWarning("Failed to move desk '{DeskId}'.", desk.Id);
            return false;
        }

        desk.LastBeaconSeenAt = state == "entered" ? DateTime.UtcNow : null;
        await _dbContext.SaveChangesAsync();

        _logger.LogInformation("Desk '{DeskId}' moved for user '{User}'.", desk.Id, email);

        await SyncDesksAsync();

        return true;
    }

    public async Task<bool> ProcessHeartbeatAsync(string email)
    {
        var employee = await _dbContext.Employees
            .Include(e => e.Desk)
            .FirstOrDefaultAsync(e => e.Email == email);

        if (employee?.Desk == null)
        {
            _logger.LogWarning("No desk is assigned to user '{User}'.", email);
            return false;
        }

        employee.Desk.LastBeaconSeenAt = DateTime.UtcNow;
        await _dbContext.SaveChangesAsync();
        return true;
    }

    public async Task ResetDesksWithStaleHeartbeatsAsync()
    {
        var staleBefore = DateTime.UtcNow.AddHours(-1);
        var desks = await _dbContext.Desks
            .AsNoTracking()
            .Where(d => d.EmployeeId != null && d.LastBeaconSeenAt != null && d.LastBeaconSeenAt < staleBefore)
            .ToListAsync();

        foreach (var desk in desks)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(desk.ExternalDeskId))
                {
                    _logger.LogWarning("Desk '{DeskId}' has no external API ID.", desk.Id);
                    continue;
                }

                var stillStaleBefore = DateTime.UtcNow.AddHours(-1);
                var isStillStale = await _dbContext.Desks
                    .AsNoTracking()
                    .AnyAsync(d => d.Id == desk.Id
                        && d.EmployeeId != null
                        && d.LastBeaconSeenAt == desk.LastBeaconSeenAt
                        && d.LastBeaconSeenAt < stillStaleBefore);

                if (!isStillStale)
                {
                    continue;
                }

                var moved = await _deskClient.SetDeskPositionAsync(desk.ExternalDeskId, (int)desk.CompanyHeight);
                if (!moved)
                {
                    _logger.LogWarning("Failed to reset desk '{DeskId}' after stale beacon heartbeat.", desk.Id);
                    continue;
                }

                await _dbContext.Desks
                    .Where(d => d.Id == desk.Id
                        && d.EmployeeId != null
                        && d.LastBeaconSeenAt == desk.LastBeaconSeenAt)
                    .ExecuteUpdateAsync(update => update.SetProperty(d => d.LastBeaconSeenAt, (DateTime?)null));
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to reset desk '{DeskId}' after stale beacon heartbeat.", desk.Id);
            }
        }
    }

    public async Task<List<Desk>> GetDesksAsync()
    {
        return await _dbContext.Desks
            .AsNoTracking()
            .ToListAsync();
    }

    public async Task<Desk?> GetDeskByIdAsync(Guid deskId)
    {
        return await _dbContext.Desks
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == deskId);
    }

    public async Task<bool> SetDeskHeightAsync(string deskId, DeskPosition heightUpdate)
    {
        var result = await _deskClient.SetDeskPositionAsync(deskId, heightUpdate.PositionMm);

        if (!result)
        {
            _logger.LogWarning("Failed to update height of desk '{DeskId}'.", deskId);
            return false;
        }

        _logger.LogInformation(
            "Updated height of desk '{DeskId}' to {Height} mm.",
            deskId,
            heightUpdate.PositionMm);

        return true;
    }

    public async Task<bool> SetAllDesksHeightAsync(DeskPosition heightUpdate)
    {
        var deskIds = await _deskClient.GetAllDeskIdsAsync();

        if (deskIds == null || deskIds.Count == 0)
        {
            _logger.LogWarning("No virtual desks were found.");
            return false;
        }

        var allSucceeded = true;

        foreach (var deskId in deskIds)
        {
            var result = await SetDeskHeightAsync(deskId, heightUpdate);
            allSucceeded = allSucceeded && result;
        }

        return allSucceeded;
    }

    public async Task<bool> AssignDeskAsync(Guid deskId, DeskOwnershipStatus assignment)
    {
        var desk = await _dbContext.Desks
            .FirstOrDefaultAsync(d => d.Id == deskId);

        var employeeExists = await _dbContext.Employees
            .AnyAsync(e => e.Id == assignment.UserId);

        if (desk == null || !employeeExists)
        {
            _logger.LogWarning(
                "Cannot assign desk '{DeskId}' to user '{UserId}'. Desk or user was not found.",
                deskId,
                assignment.UserId);
            return false;
        }

        if (desk.EmployeeId.HasValue && desk.EmployeeId != assignment.UserId)
        {
            _logger.LogWarning("Desk '{DeskId}' is already assigned.", deskId);
            return false;
        }

        var employeeExistingDesk = await _dbContext.Desks.FirstOrDefaultAsync(d => d.EmployeeId == assignment.UserId && d.Id != deskId);

        if (employeeExistingDesk!=null)
        {
            _logger.LogInformation("User '{UserId}' already has another desk. User will be moved with settings to new desk", assignment.UserId);
            desk.PreferredHeight =employeeExistingDesk.PreferredHeight;
            desk.SecondHeight =employeeExistingDesk.SecondHeight;
            if(!await UnassignDeskAsync(employeeExistingDesk.Id,assignment))
            {
                _logger.LogWarning($"Desk {employeeExistingDesk.Id} could not be unassigned.");
                return false;
            }
        }

        if (!desk.DepartmentId.HasValue || desk.Minor == null || string.IsNullOrWhiteSpace(desk.ExternalDeskId))
        {
            _logger.LogWarning(
                "Cannot assign desk '{DeskId}' because it is not fully configured.",
                deskId);
            return false;
        }
        desk.EmployeeId = assignment.UserId;
        await _dbContext.SaveChangesAsync();

        _logger.LogInformation("Assigning desk '{DeskId}' to user '{UserId}'.", deskId, assignment.UserId);
        return true;
    }

    public async Task<bool> UnassignDeskAsync(Guid deskId, DeskOwnershipStatus unassignment)
    {
        var desk = await _dbContext.Desks
            .FirstOrDefaultAsync(d => d.Id == deskId);

        if (desk == null || desk.EmployeeId != unassignment.UserId)
        {
            _logger.LogWarning(
                "Cannot unassign desk '{DeskId}' from user '{UserId}'. Assignment was not found.",
                deskId,
                unassignment.UserId);
            return false;
        }

        desk.EmployeeId = null;
        await _dbContext.SaveChangesAsync();

        _logger.LogInformation("Unassigning desk '{DeskId}' from user '{UserId}'.", deskId, unassignment.UserId);
        return true;
    }
    public async Task<int> SyncDesksAsync()
    {
        var externalIds = await _deskClient.GetAllDeskIdsAsync();

        if (externalIds == null)
        {
            return 0;
        }

        var existingDesks = await _dbContext.Desks.ToListAsync();
        var createdCount = 0;

        foreach (var externalId in externalIds)
        {
            if (string.IsNullOrWhiteSpace(externalId))
            {
                continue;
            }

            var exists = existingDesks.Any(d =>
                d.ExternalDeskId == externalId);

            if (exists)
            {
                continue;
            }

            _dbContext.Desks.Add(new Desk
            {
                Id = Guid.NewGuid(),
                ExternalDeskId = externalId,
                Minor = null,
                DepartmentId = null,
                EmployeeId = null,
                PreferredHeight = 750,
                SecondHeight = 1500,
                CompanyHeight = 750
            });

            createdCount++;
        }

        //added this because we just get tables that he has but never remove the tables only we have
        //var desksToDelete = existingDesks.Where(d => !externalIds.Contains(d.ExternalDeskId)).ToList();
        //_logger.LogInformation($"Some desks were decomissioned. Dropping {desksToDelete.Count()} desks.");
        //foreach (var desk in desksToDelete)
        //{
        //    var tickets = _dbContext.Tickets.Where(t => t.DeskId == desk.Id);
        //    _logger.LogInformation($"Desk {desk.Id} has tickets. Deleting {tickets.Count()} tickets.");
        //    _dbContext.Tickets.RemoveRange(tickets);
        //}
        //_dbContext.Desks.RemoveRange(desksToDelete);

        await _dbContext.SaveChangesAsync();
        return createdCount;
    }

    public async Task<bool> UpdateDeskMinorMajorAsync(Guid deskId, Dictionary<string, int?> values)
    {
        var desk = await _dbContext.Desks
            .FirstOrDefaultAsync(d => d.Id == deskId);

        if (desk == null)
        {
            _logger.LogWarning("Desk '{DeskId}' not found for updating minor/major.", deskId);
            return false;
        }

        if (values.TryGetValue("minor", out var minor))
        {
            desk.Minor = minor;
        }

        if (values.TryGetValue("major", out var major))
        {
            if (major.HasValue)
            {
                var department = await _dbContext.Departments
                    .FirstOrDefaultAsync(d => d.Major == major.Value);

                if (department == null)
                {
                    _logger.LogWarning("No department with major '{Major}' found.", major.Value);
                    return false;
                }

                desk.DepartmentId = department.Id;
            }
            else
            {
                desk.DepartmentId = null;
            }
        }

        await _dbContext.SaveChangesAsync();
        _logger.LogInformation("Updated desk '{DeskId}'.", deskId);
        return true;
    }

    public async Task<bool> LiftDesksByMajorAsync(int major)
    {
        var desksToLift = await _dbContext.Desks
            .Where(d => d.Department != null && d.Department.Major == major)
            .ToListAsync();

        if (!desksToLift.Any())
        {
            _logger.LogWarning("No desks found for major '{Major}'.", major);
            return false;
        }

        var succeeded = await LiftDesksAsync(desksToLift);

        if (succeeded)
        {
            _logger.LogInformation("Lifted all desks for major '{Major}'.", major);
        }

        return succeeded;
    }

    public async Task<bool> LiftDesksByMajorMinorAsync(int major, int minor)
    {
        var desksToLift = await _dbContext.Desks
            .Where(d => d.Department != null && d.Department.Major == major && d.Minor == minor)
            .ToListAsync();

        if (!desksToLift.Any())
        {
            _logger.LogWarning("No desks found for department with major '{Major}' and minor '{Minor}'.", major, minor);
            return false;
        }

        var succeeded = await LiftDesksAsync(desksToLift);

        if (succeeded)
        {
            _logger.LogInformation("Lifted all desks for major '{Major}' and minor '{Minor}'.", major, minor);
        }

        return succeeded;
    }

    public async Task<bool> LiftDesksByDepartmentIdAsync(Guid departmentId, string userEmail)
    {
        var employee = await _dbContext.Employees
            .Include(e => e.Admin)
                .ThenInclude(a => a!.Departments)
            .Include(e => e.WorksIn)
            .FirstOrDefaultAsync(e => e.Email == userEmail);

        if (employee == null)
        {
            _logger.LogWarning("User '{Email}' not found while trying to lift department desks.", userEmail);
            return false;
        }

        bool isAuthorized = false;
        var role = employee.Role?.ToLowerInvariant();

        switch (role)
        {
            case "admin":
            {
                var admin = await _dbContext.Admins
                    .Include(a => a.Departments)
                    .FirstOrDefaultAsync(a => (a.Employee != null && a.Employee.Email == userEmail) || a.EmployeeId == employee.Id);

                if (admin != null && admin.Departments.Any(d => d.Id == departmentId))
                {
                    isAuthorized = true;
                }

                break;
            }
            case "cleaner":
            {
                var worksInMatch = await _dbContext.WorksIn
                    .AnyAsync(w => w.EmployeeId == employee.Id && w.DepartmentId == departmentId);

                if (worksInMatch)
                {
                    isAuthorized = true;
                }

                break;
            }
        }

        if (!isAuthorized)
        {
            _logger.LogWarning("User '{Email}' (Role: {Role}) is not assigned to department '{DepartmentId}' and cannot lift its desks.", userEmail, employee.Role, departmentId);
            return false;
        }

        var desksToLift = await _dbContext.Desks
            .Where(d => d.DepartmentId == departmentId)
            .ToListAsync();

        if (!desksToLift.Any())
        {
            _logger.LogWarning("No desks found for department ID '{DepartmentId}'.", departmentId);
            return false;
        }

        var succeeded = await LiftDesksAsync(desksToLift);

        if (succeeded)
        {
            _logger.LogInformation("Lifted all desks for department ID '{DepartmentId}' by user '{Email}'.", departmentId, userEmail);
        }

        return succeeded;
    }

    public async Task<bool> LiftDesksByDepartmentIdAsync(Guid departmentId)
    {
        var desksToLift = await _dbContext.Desks
            .Where(d => d.DepartmentId == departmentId)
            .ToListAsync();

        if (!desksToLift.Any())
        {
            _logger.LogWarning("No desks found for department '{DepartmentId}'.", departmentId);
            return false;
        }
        
        var succeeded = await LiftDesksAsync(desksToLift);

        if (succeeded)
        {
            _logger.LogInformation("Lifted all desks for department '{DepartmentId}'.", departmentId);
        }
        
        return succeeded;
    }

    private async Task<bool> LiftDesksAsync(List<Desk> desks)
    {
        var allSucceeded = true;

        foreach (var desk in desks)
        {
            if (string.IsNullOrWhiteSpace(desk.ExternalDeskId))
            {
                _logger.LogWarning("Desk '{DeskId}' has no external API ID.", desk.Id);
                allSucceeded = false;
                continue;
            }

            try
            {
                var succeeded = await _deskClient.SetDeskPositionAsync(
                    desk.ExternalDeskId,
                    (int)desk.CompanyHeight);

                if (!succeeded)
                {
                    _logger.LogWarning("Failed to lift desk '{DeskId}'.", desk.Id);
                    allSucceeded = false;
                }
            }
            catch (Exception exception)
            {
                _logger.LogError(exception, "Failed to lift desk '{DeskId}'.", desk.Id);
                allSucceeded = false;
            }
        }

        return allSucceeded;
    }
}

public sealed class DeskHeartbeatMonitor : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DeskHeartbeatMonitor> _logger;

    public DeskHeartbeatMonitor(IServiceScopeFactory scopeFactory, ILogger<DeskHeartbeatMonitor> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var deskService = scope.ServiceProvider.GetRequiredService<DeskService>();
                await deskService.ResetDesksWithStaleHeartbeatsAsync();
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(exception, "Failed to process stale beacon heartbeats.");
            }
        }
    }
}