using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Backend.Controllers;
using Backend.Database;
using Backend.Models;
using Backend.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace TestProject1;

[TestFixture]
public class UserServiceTests
{
    private AppDbContext _context = null!;
    private PasswordService _passwordService = null!;
    private UserService _service = null!;

    [SetUp]
    public void SetUp()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        _context = new AppDbContext(options);
        _passwordService = new PasswordService();
        _service = new UserService(_context, NullLogger<UserService>.Instance, _passwordService);
    }

    [TearDown]
    public void TearDown()
    {
        _context.Database.EnsureDeleted();
        _context.Dispose();
    }

    [Test]
    public async Task ListAsync_Positive()
    {
        var activeEmp = new Employee { Id = Guid.NewGuid(), Name = "Active", Email = "active@test.com", AccountStatus = "active" };
        var pendingEmp = new Employee { Id = Guid.NewGuid(), Name = "Pending", Email = "pending@test.com", AccountStatus = "pending" };
        _context.Employees.AddRange(activeEmp, pendingEmp);
        await _context.SaveChangesAsync();

        var result = await _service.ListAsync();

        Assert.That(result, Has.Count.EqualTo(1));
        Assert.That(result[0].Email, Is.EqualTo("active@test.com"));
    }

    [Test]
    public async Task ListAsync_Negative()
    {
        var pendingEmp = new Employee { Id = Guid.NewGuid(), Name = "Pending", Email = "pending@test.com", AccountStatus = "pending" };
        _context.Employees.Add(pendingEmp);
        await _context.SaveChangesAsync();

        var result = await _service.ListAsync();

        Assert.That(result, Is.Empty);
    }

    [Test]
    public async Task ListAsync_Edge()
    {
        var activeEmp = new Employee { Id = Guid.NewGuid(), Name = "NoRel", Email = "norel@test.com", AccountStatus = "active", Desk = null, Admin = null };
        _context.Employees.Add(activeEmp);
        await _context.SaveChangesAsync();

        var result = await _service.ListAsync();

        Assert.That(result, Has.Count.EqualTo(1));
        Assert.That(result[0].Desk, Is.Null);
        Assert.That(result[0].Admin, Is.Null);
    }

    [Test]
    public async Task GetAsync_Positive()
    {
        var empId = Guid.NewGuid();
        var emp = new Employee { Id = empId, Name = "Target", Email = "target@test.com" };
        _context.Employees.Add(emp);
        await _context.SaveChangesAsync();

        var result = await _service.GetAsync(empId);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Id, Is.EqualTo(empId));
    }

    [Test]
    public async Task GetAsync_Negative()
    {
        var result = await _service.GetAsync(Guid.NewGuid());

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task GetAsync_Edge()
    {
        var result = await _service.GetAsync(Guid.Empty);

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task GetPendingAsync_Positive()
    {
        var pendingEmp = new Employee { Id = Guid.NewGuid(), Email = "p@test.com", AccountStatus = "pending" };
        var inactiveEmp = new Employee { Id = Guid.NewGuid(), Email = "i@test.com", AccountStatus = "inactive" };
        var activeEmp = new Employee { Id = Guid.NewGuid(), Email = "a@test.com", AccountStatus = "active" };

        _context.Employees.AddRange(pendingEmp, inactiveEmp, activeEmp);
        await _context.SaveChangesAsync();

        var result = await _service.GetPendingAsync();

        Assert.That(result, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task GetPendingAsync_Negative()
    {
        var activeEmp = new Employee { Id = Guid.NewGuid(), Email = "a@test.com", AccountStatus = "active" };
        _context.Employees.Add(activeEmp);
        await _context.SaveChangesAsync();

        var result = await _service.GetPendingAsync();

        Assert.That(result, Is.Empty);
    }

    [Test]
    public async Task GetPendingAsync_Edge()
    {
        var activeEmp = new Employee { Id = Guid.NewGuid(), Email = "active@test.com", AccountStatus = "active" };
        _context.Employees.Add(activeEmp);
        await _context.SaveChangesAsync();

        var result = await _service.GetPendingAsync();

        Assert.That(result, Is.Empty);
    }

    [Test]
    public async Task CreateAsync_Employee_Positive()
    {
        var emp = new Employee
        {
            Name = "New User",
            Email = "new@test.com",
            PasswordHash = "RawPassword123"
        };

        var result = await _service.CreateAsync(emp);

        Assert.That(result, Is.Not.Null);
        Assert.That(result.Id, Is.Not.EqualTo(Guid.Empty));
        Assert.That(result.AccountStatus, Is.EqualTo("pending"));
        Assert.That(result.Role, Is.EqualTo("default"));
        Assert.That(result.PasswordHash, Is.Not.EqualTo("RawPassword123"));
    }

    [Test]
    public async Task CreateAsync_Employee_Negative()
    {
        var existing = new Employee { Id = Guid.NewGuid(), Email = "dup@test.com", Name = "Existing" };
        _context.Employees.Add(existing);
        await _context.SaveChangesAsync();

        var duplicate = new Employee { Email = "dup@test.com", Name = "Duplicate" };

        Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await _service.CreateAsync(duplicate);
        });
    }

    [Test]
    public async Task CreateAsync_Employee_Edge()
    {
        var customId = Guid.NewGuid();
        var emp = new Employee
        {
            Id = customId,
            Email = "custom@test.com",
            Name = "Custom User",
            AccountStatus = "active",
            Role = "cleaner",
            PasswordHash = "PlainPass"
        };

        var result = await _service.CreateAsync(emp);

        Assert.That(result.Id, Is.EqualTo(customId));
        Assert.That(result.AccountStatus, Is.EqualTo("active"));
        Assert.That(result.Role, Is.EqualTo("cleaner"));
    }

    [Test]
    public async Task CreateAsync_Admin_Positive()
    {
        var admin = new Admin
        {
            Name = "Super Admin",
            Email = "admin@test.com",
            PasswordHash = "AdminPass123!",
            DateOfBirth = DateOnly.FromDateTime(DateTime.Today.AddYears(-30))
        };
        if (admin.Employee != null)
        {
            admin.Employee.Role = "admin";
            admin.Employee.AccountStatus = "active";
        }

        var result = await _service.CreateAsync(admin);

        Assert.That(result, Is.Not.Null);
        var empInDb = await _context.Employees.FirstOrDefaultAsync(e => e.Email == "admin@test.com");
        Assert.That(empInDb, Is.Not.Null);
        Assert.That(empInDb!.Role, Is.EqualTo("admin"));
        Assert.That(empInDb.AccountStatus, Is.EqualTo("active"));
    }

    [Test]
    public async Task CreateAsync_Admin_Negative()
    {
        var existingEmp = new Employee { Id = Guid.NewGuid(), Email = "admin@test.com", Name = "Emp" };
        _context.Employees.Add(existingEmp);
        await _context.SaveChangesAsync();

        var admin = new Admin { Name = "Admin", Email = "admin@test.com", PasswordHash = "Pass" };

        var result = await _service.CreateAsync(admin);

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task CreateAsync_Admin_Edge()
    {
        var admin = new Admin { Name = "NoPassAdmin", Email = "nopass@test.com", PasswordHash = "" };

        var result = await _service.CreateAsync(admin);

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task UpdatePresetsAsync_Positive()
    {
        var empId = Guid.NewGuid();
        var desk = new Desk { Id = Guid.NewGuid(), EmployeeId = empId, PreferredHeight = 700, SecondHeight = 1100 };
        var emp = new Employee { Id = empId, Email = "preset@test.com", Name = "P User", Desk = desk };
        _context.Employees.Add(emp);
        await _context.SaveChangesAsync();

        var preset = new Preset { PresetHeight = 750, SecondHeight = 1150 };

        var result = await _service.UpdatePresetsAsync(empId, preset);

        Assert.That(result, Is.True);
        Assert.That(desk.PreferredHeight, Is.EqualTo(750f));
        Assert.That(desk.SecondHeight, Is.EqualTo(1150f));
    }

    [Test]
    public async Task UpdatePresetsAsync_Negative()
    {
        var preset = new Preset { PresetHeight = 800 };

        var result = await _service.UpdatePresetsAsync(Guid.NewGuid(), preset);

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task UpdatePresetsAsync_Edge()
    {
        var empId = Guid.NewGuid();
        var emp = new Employee { Id = empId, Email = "nodesknav@test.com", Name = "NoNav", Desk = null };
        var desk = new Desk { Id = Guid.NewGuid(), EmployeeId = empId, PreferredHeight = 650 };
        _context.Employees.Add(emp);
        _context.Desks.Add(desk);
        await _context.SaveChangesAsync();

        var preset = new Preset { PresetHeight = 720 };

        var result = await _service.UpdatePresetsAsync(empId, preset);

        Assert.That(result, Is.True);
        Assert.That(desk.PreferredHeight, Is.EqualTo(720f));
    }

    [Test]
    public async Task ApproveUserAsync_Positive()
    {
        var empId = Guid.NewGuid();
        var deskId = Guid.NewGuid();
        var emp = new Employee { Id = empId, Email = "emp@test.com", AccountStatus = "pending" };
        var desk = new Desk { Id = deskId };
        _context.Employees.Add(emp);
        _context.Desks.Add(desk);
        await _context.SaveChangesAsync();

        var result = await _service.ApproveUserAsync(empId, deskId);

        Assert.That(result, Is.True);
        Assert.That(emp.AccountStatus, Is.EqualTo("active"));
        Assert.That(emp.Role, Is.EqualTo("default"));
        Assert.That(desk.EmployeeId, Is.EqualTo(empId));
    }

    [Test]
    public async Task ApproveUserAsync_Negative()
    {
        var result = await _service.ApproveUserAsync(Guid.NewGuid(), Guid.NewGuid());

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task ApproveUserAsync_Edge()
    {
        var empId = Guid.NewGuid();
        var emp = new Employee { Id = empId, Email = "nodesk@test.com", AccountStatus = "pending" };
        _context.Employees.Add(emp);
        await _context.SaveChangesAsync();

        var result = await _service.ApproveUserAsync(empId, Guid.NewGuid());

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task ApproveCleanerAsync_Positive()
    {
        var empId = Guid.NewGuid();
        var oldDesk = new Desk { Id = Guid.NewGuid(), EmployeeId = empId };
        var deptId = Guid.NewGuid();
        var dept = new Department { Id = deptId, Major = 1, StartTime = new TimeOnly(8, 0) };
        var emp = new Employee { Id = empId, Email = "cleaner@test.com", AccountStatus = "pending" };

        _context.Employees.Add(emp);
        _context.Desks.Add(oldDesk);
        _context.Departments.Add(dept);
        await _context.SaveChangesAsync();

        var result = await _service.ApproveCleanerAsync(empId, new List<Guid> { deptId });

        Assert.That(result, Is.True);
        Assert.That(emp.AccountStatus, Is.EqualTo("active"));
        Assert.That(emp.Role, Is.EqualTo("cleaner"));
        Assert.That(oldDesk.EmployeeId, Is.Null);
        Assert.That(emp.WorksIn, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task ApproveCleanerAsync_Negative()
    {
        var res1 = await _service.ApproveCleanerAsync(Guid.NewGuid(), new List<Guid>());
        var res2 = await _service.ApproveCleanerAsync(Guid.NewGuid(), new List<Guid>());

        Assert.That(res1, Is.False);
        Assert.That(res2, Is.False);
    }

    [Test]
    public async Task ApproveCleanerAsync_Edge()
    {
        var empId = Guid.NewGuid();
        var emp = new Employee { Id = empId, Email = "baddept@test.com" };
        _context.Employees.Add(emp);
        await _context.SaveChangesAsync();

        var result = await _service.ApproveCleanerAsync(empId, new List<Guid> { Guid.NewGuid() });

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task ApproveAdminAsync_Positive()
    {
        var empId = Guid.NewGuid();
        var deptId = Guid.NewGuid();
        var emp = new Employee { Id = empId, Email = "toadmin@test.com" };
        var dept = new Department { Id = deptId, Major = 3 };

        _context.Employees.Add(emp);
        _context.Departments.Add(dept);
        await _context.SaveChangesAsync();

        var result = await _service.ApproveAdminAsync(empId, new List<Guid> { deptId });

        Assert.That(result, Is.True);
        Assert.That(emp.Role, Is.EqualTo("admin"));
        Assert.That(emp.AccountStatus, Is.EqualTo("active"));
        var adminInDb = await _context.Admins.FirstOrDefaultAsync(a => a.EmployeeId == empId);
        Assert.That(adminInDb, Is.Not.Null);
        Assert.That(dept.AdminId, Is.EqualTo(adminInDb!.Id));
    }

    [Test]
    public async Task ApproveAdminAsync_Negative()
    {
        var result = await _service.ApproveAdminAsync(Guid.NewGuid(), null);

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task ApproveAdminAsync_Edge()
    {
        var empId = Guid.NewGuid();
        var emp = new Employee { Id = empId, Email = "nodeps@test.com" };
        _context.Employees.Add(emp);
        await _context.SaveChangesAsync();

        var result = await _service.ApproveAdminAsync(empId, null);

        Assert.That(result, Is.True);
        Assert.That(emp.Role, Is.EqualTo("admin"));
    }

    [Test]
    public async Task RejectAsync_Positive()
    {
        var empId = Guid.NewGuid();
        var emp = new Employee { Id = empId, Email = "reject@test.com" };
        _context.Employees.Add(emp);
        await _context.SaveChangesAsync();

        var result = await _service.RejectAsync(empId);

        Assert.That(result, Is.True);
        var inDb = await _context.Employees.FindAsync(empId);
        Assert.That(inDb, Is.Null);
    }

    [Test]
    public async Task RejectAsync_Negative()
    {
        var result = await _service.RejectAsync(Guid.NewGuid());

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task RejectAsync_Edge()
    {
        var result = await _service.RejectAsync(Guid.Empty);

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task DeleteAsync_Positive()
    {
        var empId = Guid.NewGuid();
        var desk = new Desk { Id = Guid.NewGuid(), EmployeeId = empId };
        var emp = new Employee { Id = empId, Email = "del@test.com", Desk = desk };
        _context.Employees.Add(emp);
        await _context.SaveChangesAsync();

        var result = await _service.DeleteAsync(empId);

        Assert.That(result, Is.True);
        Assert.That(desk.EmployeeId, Is.Null);
        var inDb = await _context.Employees.FindAsync(empId);
        Assert.That(inDb, Is.Null);
    }

    [Test]
    public async Task DeleteAsync_Negative()
    {
        var result = await _service.DeleteAsync(Guid.NewGuid());

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task DeleteAsync_Edge()
    {
        var empId = Guid.NewGuid();
        var emp = new Employee { Id = empId, Email = "nodeskdel@test.com", Desk = null };
        _context.Employees.Add(emp);
        await _context.SaveChangesAsync();

        var result = await _service.DeleteAsync(empId);

        Assert.That(result, Is.True);
    }

    [Test]
    public async Task GetDesk_Positive()
    {
        var empId = Guid.NewGuid();
        var dept = new Department { Id = Guid.NewGuid(), Major = 42 };
        var desk = new Desk { Id = Guid.NewGuid(), Minor = 7, Department = dept };
        var emp = new Employee { Id = empId, Email = "deskinfo@test.com", Desk = desk };
        _context.Employees.Add(emp);
        await _context.SaveChangesAsync();

        var result = await _service.GetDesk(empId);

        Assert.That(result, Is.Not.Null);
    }

    [Test]
    public async Task GetDesk_Negative()
    {
        var result = await _service.GetDesk(Guid.NewGuid());

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task GetDesk_Edge()
    {
        var empId = Guid.NewGuid();
        var emp = new Employee { Id = empId, Email = "nodeskdept@test.com", Desk = null };
        _context.Employees.Add(emp);
        await _context.SaveChangesAsync();

        var result = await _service.GetDesk(empId);

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task GetDepartments_Positive()
    {
        var empId = Guid.NewGuid();
        var adminId = Guid.NewGuid();
        var dept = new Department { Id = Guid.NewGuid(), Major = 10, AdminId = adminId };
        var admin = new Admin { Id = adminId, EmployeeId = empId, Departments = new List<Department> { dept } };
        _context.Admins.Add(admin);
        await _context.SaveChangesAsync();

        var result = await _service.GetDepartments(empId);

        Assert.That(result, Is.Not.Null);
    }

    [Test]
    public async Task GetDepartments_Negative()
    {
        var empId = Guid.NewGuid();
        var emp = new Employee { Id = empId, Email = "nodeps@test.com" };
        _context.Employees.Add(emp);
        await _context.SaveChangesAsync();

        var result = await _service.GetDepartments(empId);

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task GetDepartments_Edge()
    {
        var empId = Guid.NewGuid();
        var deptId = Guid.NewGuid();
        var dept = new Department { Id = deptId, Major = 5 };
        var worksIn = new WorksIn { EmployeeId = empId, DepartmentId = deptId, Department = dept };
        _context.WorksIn.Add(worksIn);
        await _context.SaveChangesAsync();

        var result = await _service.GetDepartments(empId);

        Assert.That(result, Is.Not.Null);
    }
}
