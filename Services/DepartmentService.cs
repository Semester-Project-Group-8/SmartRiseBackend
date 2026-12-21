using Backend.Database;
using Backend.Models;
using Backend.Workers;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services;

public class DepartmentService
{
    private readonly AppDbContext _context;
    private readonly ILogger<DepartmentService> _logger;
    private readonly ReturnHeightJobScheduler? _scheduler;

    public DepartmentService(AppDbContext context, ILogger<DepartmentService> logger, ReturnHeightJobScheduler? scheduler = null)
    {
        _context = context;
        _logger = logger;
        _scheduler = scheduler;
    }

    public async Task<List<Department>> ListAsync()
    {
        var departments = await _context.Departments
            .Include(d => d.Admin)
            .ToListAsync();

        foreach (var dept in departments)
        {
            if (dept.Admin != null)
            {
                dept.AdminId = dept.Admin.EmployeeId;
            }
        }

        return departments;
    }

    public async Task<Department?> GetAsync(Guid id)
    {
        var department = await _context.Departments
            .Include(d => d.Admin)
            .FirstOrDefaultAsync(d => d.Id == id);

        if (department?.Admin != null)
        {
            department.AdminId = department.Admin.EmployeeId;
        }

        return department;
    }

    public async Task<Department?> CreateAsync(Department department)
    {
        _context.Departments.Add(department);

        await _context.SaveChangesAsync();
        _scheduler?.ScheduleDepartment(department);
        return department;
    }

    public async Task<bool> UpdateEndTime(Guid id, TimeOnly endTime)
    {
        var department = await _context.Departments.FirstOrDefaultAsync(d => d.Id == id);
        if (department == null) return false;
        department.EndTime = endTime;
        await  _context.SaveChangesAsync();
        _scheduler?.ScheduleDepartment(department);
        return true;
    }

    public async Task<bool> UpdateDepartmentHeightAsync(Guid id, float height)
    {
        var departmentExists = await _context.Departments.AnyAsync(d => d.Id == id);
        if (!departmentExists) return false;

        var desks = await _context.Desks
            .Where(d => d.DepartmentId == id)
            .ToListAsync();

        foreach (Desk desk in desks)
        {
            desk.CompanyHeight = height;
        }

        await _context.SaveChangesAsync();
        _logger.LogInformation("Updated company height for department '{Id}' to {Height}.", id, height);
        return true;
    }
}
