using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Backend.Database;
using Backend.Models;
using Backend.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace TestProject1;

[TestFixture]
public class DepartmentServiceTests
{
    private AppDbContext _context = null!;
    private DepartmentService _service = null!;

    [SetUp]
    public void SetUp()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        _context = new AppDbContext(options);
        _service = new DepartmentService(_context, NullLogger<DepartmentService>.Instance);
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
        var empId = Guid.NewGuid();
        var admin = new Admin { Id = Guid.NewGuid(), EmployeeId = empId };
        var dept = new Department { Id = Guid.NewGuid(), Major = 1, Admin = admin };
        _context.Departments.Add(dept);
        await _context.SaveChangesAsync();

        var result = await _service.ListAsync();

        Assert.That(result, Has.Count.EqualTo(1));
        Assert.That(result[0].AdminId, Is.EqualTo(empId));
    }

    [Test]
    public async Task ListAsync_Negative()
    {
        var result = await _service.ListAsync();

        Assert.That(result, Is.Empty);
    }

    [Test]
    public async Task ListAsync_Edge()
    {
        var dept = new Department { Id = Guid.NewGuid(), Major = 2, Admin = null };
        _context.Departments.Add(dept);
        await _context.SaveChangesAsync();

        var result = await _service.ListAsync();

        Assert.That(result, Has.Count.EqualTo(1));
        Assert.That(result[0].AdminId, Is.Null);
    }

    [Test]
    public async Task GetAsync_Positive()
    {
        var empId = Guid.NewGuid();
        var admin = new Admin { Id = Guid.NewGuid(), EmployeeId = empId };
        var deptId = Guid.NewGuid();
        var dept = new Department { Id = deptId, Major = 10, Admin = admin };
        _context.Departments.Add(dept);
        await _context.SaveChangesAsync();

        var result = await _service.GetAsync(deptId);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Id, Is.EqualTo(deptId));
        Assert.That(result.AdminId, Is.EqualTo(empId));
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
        var deptId = Guid.NewGuid();
        var dept = new Department { Id = deptId, Major = 5, Admin = null };
        _context.Departments.Add(dept);
        await _context.SaveChangesAsync();

        var result = await _service.GetAsync(deptId);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.AdminId, Is.Null);
    }

    [Test]
    public async Task CreateAsync_Positive()
    {
        var dept = new Department { Id = Guid.NewGuid(), Major = 100 };

        var result = await _service.CreateAsync(dept);

        Assert.That(result, Is.Not.Null);
        var inDb = await _context.Departments.FindAsync(dept.Id);
        Assert.That(inDb, Is.Not.Null);
        Assert.That(inDb!.Major, Is.EqualTo(100));
    }

    [Test]
    public async Task CreateAsync_Negative()
    {
        var deptId = Guid.NewGuid();
        var dept1 = new Department { Id = deptId, Major = 1 };
        var dept2 = new Department { Id = deptId, Major = 2 };

        _context.Departments.Add(dept1);
        await _context.SaveChangesAsync();

        Assert.CatchAsync(async () =>
        {
            await _service.CreateAsync(dept2);
        });
    }

    [Test]
    public async Task CreateAsync_Edge()
    {
        var dept = new Department { Id = Guid.Empty, Major = 50 };

        var result = await _service.CreateAsync(dept);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Id, Is.Not.EqualTo(Guid.Empty));
    }

    [Test]
    public async Task UpdateEndTime_Positive()
    {
        var deptId = Guid.NewGuid();
        var dept = new Department { Id = deptId, Major = 105, EndTime = new TimeOnly(17, 0) };
        _context.Departments.Add(dept);
        await _context.SaveChangesAsync();

        var result = await _service.UpdateEndTime(deptId, new TimeOnly(18, 0));

        Assert.That(result, Is.True);
        Assert.That(dept.EndTime, Is.EqualTo(new TimeOnly(18, 0)));
    }

    [Test]
    public async Task UpdateEndTime_Negative()
    {
        var result = await _service.UpdateEndTime(Guid.NewGuid(), new TimeOnly(18, 0));

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task UpdateEndTime_Edge()
    {
        var deptId = Guid.NewGuid();
        var dept = new Department { Id = deptId, Major = 105 };
        _context.Departments.Add(dept);
        await _context.SaveChangesAsync();

        var result = await _service.UpdateEndTime(deptId, TimeOnly.MinValue);

        Assert.That(result, Is.True);
        Assert.That(dept.EndTime, Is.EqualTo(TimeOnly.MinValue));
    }

    [Test]
    public async Task UpdateDepartmentHeightAsync_Positive()
    {
        var deptId = Guid.NewGuid();
        var dept = new Department { Id = deptId, Major = 105 };
        var desk1 = new Desk { Id = Guid.NewGuid(), DepartmentId = deptId, CompanyHeight = 100 };
        var desk2 = new Desk { Id = Guid.NewGuid(), DepartmentId = deptId, CompanyHeight = 100 };

        _context.Departments.Add(dept);
        _context.Desks.AddRange(desk1, desk2);
        await _context.SaveChangesAsync();

        var result = await _service.UpdateDepartmentHeightAsync(deptId, 120f);

        Assert.That(result, Is.True);
        Assert.That(desk1.CompanyHeight, Is.EqualTo(120f));
        Assert.That(desk2.CompanyHeight, Is.EqualTo(120f));
    }

    [Test]
    public async Task UpdateDepartmentHeightAsync_Negative()
    {
        var result = await _service.UpdateDepartmentHeightAsync(Guid.NewGuid(), 120f);

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task UpdateDepartmentHeightAsync_Edge()
    {
        var deptId = Guid.NewGuid();
        var dept = new Department { Id = deptId, Major = 105 };
        _context.Departments.Add(dept);
        await _context.SaveChangesAsync();

        var result = await _service.UpdateDepartmentHeightAsync(deptId, 120f);

        Assert.That(result, Is.True);
    }
}
