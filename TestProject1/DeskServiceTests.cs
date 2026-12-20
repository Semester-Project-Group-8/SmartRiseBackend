using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Backend.Clients;
using Backend.Database;
using Backend.Models;
using Backend.Models.DeskApi;
using Backend.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace TestProject1;

[TestFixture]
public class DeskServiceTests
{
    private AppDbContext _context = null!;
    private DeskService _service = null!;
    private MockHttpMessageHandler _httpHandler = null!;

    [SetUp]
    public void SetUp()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        _context = new AppDbContext(options);

        _httpHandler = new MockHttpMessageHandler();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                { "Wifi2Ble:BaseUrl", "http://localhost/" },
                { "Wifi2Ble:ApiKey", "test-key" }
            })
            .Build();

        var httpClient = new HttpClient(_httpHandler);
        var deskClient = new DeskClient(httpClient, config);

        _service = new DeskService(
            NullLogger<DeskService>.Instance,
            _context,
            deskClient);
    }

    [TearDown]
    public void TearDown()
    {
        _httpHandler?.Dispose();
        _context.Database.EnsureDeleted();
        _context.Dispose();
    }

    [Test]
    public async Task ProcessDetectionAsync_Positive()
    {
        _httpHandler.ResponseFactory = req => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("[\"desk-1\"]", Encoding.UTF8, "application/json")
        };

        var empId = Guid.NewGuid();
        var desk = new Desk
        {
            Id = Guid.NewGuid(),
            EmployeeId = empId,
            ExternalDeskId = "desk-1",
            PreferredHeight = 850
        };
        var emp = new Employee { Id = empId, Email = "user@test.com", Desk = desk, Role = "employee" };

        _context.Employees.Add(emp);
        await _context.SaveChangesAsync();

        var result = await _service.ProcessDetectionAsync("user@test.com", "entered");

        Assert.That(result, Is.True);
    }

    [Test]
    public async Task ProcessDetectionAsync_Negative()
    {
        var result = await _service.ProcessDetectionAsync("nonexistent@test.com", "entered");

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task ProcessDetectionAsync_Edge()
    {
        _httpHandler.ResponseFactory = req => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("[]", Encoding.UTF8, "application/json")
        };

        var empId = Guid.NewGuid();
        var desk = new Desk
        {
            Id = Guid.NewGuid(),
            EmployeeId = empId,
            ExternalDeskId = "desk-1",
            LastBeaconSeenAt = DateTime.UtcNow.AddMinutes(-5)
        };
        var emp = new Employee { Id = empId, Email = "exited@test.com", Desk = desk, Role = "employee" };

        _context.Employees.Add(emp);
        await _context.SaveChangesAsync();

        var result = await _service.ProcessDetectionAsync("exited@test.com", "exited");

        Assert.That(result, Is.True);
        Assert.That(desk.LastBeaconSeenAt, Is.Null);
    }

    [Test]
    public async Task ProcessHeartbeatAsync_Positive()
    {
        var empId = Guid.NewGuid();
        var desk = new Desk { Id = Guid.NewGuid(), EmployeeId = empId };
        var emp = new Employee { Id = empId, Email = "hb@test.com", Desk = desk };

        _context.Employees.Add(emp);
        await _context.SaveChangesAsync();

        var result = await _service.ProcessHeartbeatAsync("hb@test.com");

        Assert.That(result, Is.True);
        Assert.That(desk.LastBeaconSeenAt, Is.Not.Null);
    }

    [Test]
    public async Task ProcessHeartbeatAsync_Negative()
    {
        var result = await _service.ProcessHeartbeatAsync("unknown@test.com");

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task ProcessHeartbeatAsync_Edge()
    {
        var empId = Guid.NewGuid();
        var emp = new Employee { Id = empId, Email = "nodesk@test.com", Desk = null };

        _context.Employees.Add(emp);
        await _context.SaveChangesAsync();

        var result = await _service.ProcessHeartbeatAsync("nodesk@test.com");

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task ResetDesksWithStaleHeartbeatsAsync_Positive()
    {
        _httpHandler.ResponseFactory = req => new HttpResponseMessage(HttpStatusCode.OK);

        var empId = Guid.NewGuid();
        var staleDesk = new Desk
        {
            Id = Guid.NewGuid(),
            EmployeeId = empId,
            ExternalDeskId = "ext-stale",
            CompanyHeight = 750,
            LastBeaconSeenAt = DateTime.UtcNow.AddHours(-2)
        };
        _context.Desks.Add(staleDesk);
        await _context.SaveChangesAsync();

        await _service.ResetDesksWithStaleHeartbeatsAsync();

        Assert.That(staleDesk.EmployeeId, Is.EqualTo(empId));
    }

    [Test]
    public async Task ResetDesksWithStaleHeartbeatsAsync_Negative()
    {
        var empId = Guid.NewGuid();
        var freshDesk = new Desk
        {
            Id = Guid.NewGuid(),
            EmployeeId = empId,
            LastBeaconSeenAt = DateTime.UtcNow.AddMinutes(-1)
        };
        _context.Desks.Add(freshDesk);
        await _context.SaveChangesAsync();

        await _service.ResetDesksWithStaleHeartbeatsAsync();

        Assert.That(freshDesk.EmployeeId, Is.EqualTo(empId));
    }

    [Test]
    public async Task ResetDesksWithStaleHeartbeatsAsync_Edge()
    {
        var empId = Guid.NewGuid();
        var nullBeaconDesk = new Desk
        {
            Id = Guid.NewGuid(),
            EmployeeId = empId,
            LastBeaconSeenAt = null
        };
        _context.Desks.Add(nullBeaconDesk);
        await _context.SaveChangesAsync();

        await _service.ResetDesksWithStaleHeartbeatsAsync();

        Assert.That(nullBeaconDesk.EmployeeId, Is.EqualTo(empId));
    }

    [Test]
    public async Task GetDesksAsync_Positive()
    {
        _context.Desks.AddRange(new Desk { Id = Guid.NewGuid() }, new Desk { Id = Guid.NewGuid() });
        await _context.SaveChangesAsync();

        var result = await _service.GetDesksAsync();

        Assert.That(result, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task GetDesksAsync_Negative()
    {
        var result = await _service.GetDesksAsync();

        Assert.That(result, Is.Empty);
    }

    [Test]
    public async Task GetDesksAsync_Edge()
    {
        var desk = new Desk { Id = Guid.NewGuid(), Minor = null, ExternalDeskId = "" };
        _context.Desks.Add(desk);
        await _context.SaveChangesAsync();

        var result = await _service.GetDesksAsync();

        Assert.That(result, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task GetDeskByIdAsync_Positive()
    {
        var deskId = Guid.NewGuid();
        var desk = new Desk { Id = deskId, ExternalDeskId = "desk-1" };
        _context.Desks.Add(desk);
        await _context.SaveChangesAsync();

        var result = await _service.GetDeskByIdAsync(deskId);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Id, Is.EqualTo(deskId));
    }

    [Test]
    public async Task GetDeskByIdAsync_Negative()
    {
        var result = await _service.GetDeskByIdAsync(Guid.NewGuid());

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task GetDeskByIdAsync_Edge()
    {
        var result = await _service.GetDeskByIdAsync(Guid.Empty);

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task SetDeskHeightAsync_Positive()
    {
        _httpHandler.ResponseFactory = req => new HttpResponseMessage(HttpStatusCode.OK);

        var deskId = Guid.NewGuid();
        var desk = new Desk { Id = deskId, ExternalDeskId = "ext-1" };
        _context.Desks.Add(desk);
        await _context.SaveChangesAsync();

        var update = new DeskPosition { PositionMm = 750 };

        var result = await _service.SetDeskHeightAsync(deskId.ToString(), update);

        Assert.That(result, Is.True);
    }

    [Test]
    public async Task SetDeskHeightAsync_Negative()
    {
        _httpHandler.ResponseFactory = req => new HttpResponseMessage(HttpStatusCode.InternalServerError);

        var update = new DeskPosition { PositionMm = 750 };

        var result = await _service.SetDeskHeightAsync(Guid.NewGuid().ToString(), update);

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task SetDeskHeightAsync_Edge()
    {
        _httpHandler.ResponseFactory = req => new HttpResponseMessage(HttpStatusCode.InternalServerError);

        var deskId = Guid.NewGuid();
        var desk = new Desk { Id = deskId, ExternalDeskId = "ext-err" };
        _context.Desks.Add(desk);
        await _context.SaveChangesAsync();

        var update = new DeskPosition { PositionMm = 750 };

        var result = await _service.SetDeskHeightAsync(deskId.ToString(), update);

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task SetAllDesksHeightAsync_Positive()
    {
        _httpHandler.ResponseFactory = req => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("[\"ext-1\", \"ext-2\"]", Encoding.UTF8, "application/json")
        };

        _context.Desks.AddRange(
            new Desk { Id = Guid.NewGuid(), ExternalDeskId = "ext-1" },
            new Desk { Id = Guid.NewGuid(), ExternalDeskId = "ext-2" }
        );
        await _context.SaveChangesAsync();

        var result = await _service.SetAllDesksHeightAsync(new DeskPosition { PositionMm = 800 });

        Assert.That(result, Is.True);
    }

    [Test]
    public void SetAllDesksHeightAsync_Negative()
    {
        _httpHandler.ResponseFactory = req => new HttpResponseMessage(HttpStatusCode.InternalServerError);

        _context.Desks.Add(new Desk { Id = Guid.NewGuid(), ExternalDeskId = "ext-fail" });
        _context.SaveChanges();

        Assert.ThrowsAsync<Exception>(() => _service.SetAllDesksHeightAsync(new DeskPosition { PositionMm = 800 }));
    }

    [Test]
    public async Task SetAllDesksHeightAsync_Edge()
    {
        _httpHandler.ResponseFactory = req => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("[]", Encoding.UTF8, "application/json")
        };

        var result = await _service.SetAllDesksHeightAsync(new DeskPosition { PositionMm = 800 });

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task AssignDeskAsync_Positive()
    {
        var empId = Guid.NewGuid();
        var deptId = Guid.NewGuid();
        var deskId = Guid.NewGuid();

        var emp = new Employee { Id = empId, Email = "assign@test.com" };
        var desk = new Desk
        {
            Id = deskId,
            DepartmentId = deptId,
            Minor = 1,
            ExternalDeskId = "ext-1",
            EmployeeId = null
        };

        _context.Employees.Add(emp);
        _context.Desks.Add(desk);
        await _context.SaveChangesAsync();

        var status = new DeskOwnershipStatus { UserId = empId };

        var result = await _service.AssignDeskAsync(deskId, status);

        Assert.That(result, Is.True);
        Assert.That(desk.EmployeeId, Is.EqualTo(empId));
    }

    [Test]
    public async Task AssignDeskAsync_Negative()
    {
        var status = new DeskOwnershipStatus { UserId = Guid.NewGuid() };

        var result = await _service.AssignDeskAsync(Guid.NewGuid(), status);

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task AssignDeskAsync_Edge()
    {
        var empId = Guid.NewGuid();
        var deskId = Guid.NewGuid();

        var emp = new Employee { Id = empId, Email = "unconfig@test.com" };
        var desk = new Desk
        {
            Id = deskId,
            DepartmentId = null,
            Minor = null,
            ExternalDeskId = ""
        };

        _context.Employees.Add(emp);
        _context.Desks.Add(desk);
        await _context.SaveChangesAsync();

        var status = new DeskOwnershipStatus { UserId = empId };

        var result = await _service.AssignDeskAsync(deskId, status);

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task UnassignDeskAsync_Positive()
    {
        var empId = Guid.NewGuid();
        var deskId = Guid.NewGuid();
        var desk = new Desk { Id = deskId, EmployeeId = empId };
        _context.Desks.Add(desk);
        await _context.SaveChangesAsync();

        var status = new DeskOwnershipStatus { UserId = empId };

        var result = await _service.UnassignDeskAsync(deskId, status);

        Assert.That(result, Is.True);
        Assert.That(desk.EmployeeId, Is.Null);
    }

    [Test]
    public async Task UnassignDeskAsync_Negative()
    {
        var status = new DeskOwnershipStatus { UserId = Guid.NewGuid() };

        var result = await _service.UnassignDeskAsync(Guid.NewGuid(), status);

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task UnassignDeskAsync_Edge()
    {
        var empId = Guid.NewGuid();
        var otherUserId = Guid.NewGuid();
        var deskId = Guid.NewGuid();
        var desk = new Desk { Id = deskId, EmployeeId = empId };
        _context.Desks.Add(desk);
        await _context.SaveChangesAsync();

        var status = new DeskOwnershipStatus { UserId = otherUserId };

        var result = await _service.UnassignDeskAsync(deskId, status);

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task SyncDesksAsync_Positive()
    {
        _httpHandler.ResponseFactory = req =>
        {
            if (req.RequestUri!.AbsolutePath.EndsWith("/desks"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("[\"ext-100\"]", Encoding.UTF8, "application/json")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        };

        var count = await _service.SyncDesksAsync();

        Assert.That(count, Is.EqualTo(1));
        var deskInDb = await _context.Desks.FirstOrDefaultAsync(d => d.ExternalDeskId == "ext-100");
        Assert.That(deskInDb, Is.Not.Null);
    }

    [Test]
    public void SyncDesksAsync_Negative()
    {
        _httpHandler.ResponseFactory = req => new HttpResponseMessage(HttpStatusCode.InternalServerError);

        Assert.ThrowsAsync<Exception>(() => _service.SyncDesksAsync());
    }

    [Test]
    public async Task SyncDesksAsync_Edge()
    {
        var existingDesk = new Desk { Id = Guid.NewGuid(), ExternalDeskId = "ext-200", CompanyHeight = 600 };
        _context.Desks.Add(existingDesk);
        await _context.SaveChangesAsync();

        _httpHandler.ResponseFactory = req =>
        {
            if (req.RequestUri!.AbsolutePath.EndsWith("/desks"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("[\"ext-200\"]", Encoding.UTF8, "application/json")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        };

        var count = await _service.SyncDesksAsync();

        Assert.That(count, Is.EqualTo(0));
        Assert.That(await _context.Desks.CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task UpdateDeskMinorMajorAsync_Positive()
    {
        var dept = new Department { Id = Guid.NewGuid(), Major = 10 };
        var deskId = Guid.NewGuid();
        var desk = new Desk { Id = deskId };
        _context.Departments.Add(dept);
        _context.Desks.Add(desk);
        await _context.SaveChangesAsync();

        var values = new Dictionary<string, int?>
        {
            { "minor", 5 },
            { "major", 10 }
        };

        var result = await _service.UpdateDeskMinorMajorAsync(deskId, values);

        Assert.That(result, Is.True);
        Assert.That(desk.Minor, Is.EqualTo(5));
        Assert.That(desk.DepartmentId, Is.EqualTo(dept.Id));
    }

    [Test]
    public async Task UpdateDeskMinorMajorAsync_Negative()
    {
        var result = await _service.UpdateDeskMinorMajorAsync(Guid.NewGuid(), new Dictionary<string, int?>());

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task UpdateDeskMinorMajorAsync_Edge()
    {
        var deskId = Guid.NewGuid();
        var desk = new Desk { Id = deskId, Minor = 1 };
        _context.Desks.Add(desk);
        await _context.SaveChangesAsync();

        var result = await _service.UpdateDeskMinorMajorAsync(deskId, new Dictionary<string, int?>());

        Assert.That(result, Is.True);
        Assert.That(desk.Minor, Is.EqualTo(1));
    }

    [Test]
    public async Task LiftDesksByMajorAsync_Positive()
    {
        _httpHandler.ResponseFactory = req => new HttpResponseMessage(HttpStatusCode.OK);

        var dept = new Department { Id = Guid.NewGuid(), Major = 10 };
        var desk = new Desk { Id = Guid.NewGuid(), Department = dept, DepartmentId = dept.Id, ExternalDeskId = "desk-maj", CompanyHeight = 900 };
        _context.Departments.Add(dept);
        _context.Desks.Add(desk);
        await _context.SaveChangesAsync();

        var result = await _service.LiftDesksByMajorAsync(10);

        Assert.That(result, Is.True);
    }

    [Test]
    public async Task LiftDesksByMajorAsync_Negative()
    {
        var result = await _service.LiftDesksByMajorAsync(999);

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task LiftDesksByMajorAsync_Edge()
    {
        var dept = new Department { Id = Guid.NewGuid(), Major = 15 };
        var desk = new Desk { Id = Guid.NewGuid(), Department = dept, DepartmentId = dept.Id, ExternalDeskId = "", Minor = null };
        _context.Departments.Add(dept);
        _context.Desks.Add(desk);
        await _context.SaveChangesAsync();

        var result = await _service.LiftDesksByMajorAsync(15);

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task LiftDesksByMajorMinorAsync_Positive()
    {
        _httpHandler.ResponseFactory = req => new HttpResponseMessage(HttpStatusCode.OK);

        var dept = new Department { Id = Guid.NewGuid(), Major = 20 };
        var desk = new Desk { Id = Guid.NewGuid(), Minor = 5, Department = dept, DepartmentId = dept.Id, ExternalDeskId = "ext-mm", CompanyHeight = 950 };
        _context.Departments.Add(dept);
        _context.Desks.Add(desk);
        await _context.SaveChangesAsync();

        var result = await _service.LiftDesksByMajorMinorAsync(20, 5);

        Assert.That(result, Is.True);
    }

    [Test]
    public async Task LiftDesksByMajorMinorAsync_Negative()
    {
        var result = await _service.LiftDesksByMajorMinorAsync(20, 999);

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task LiftDesksByMajorMinorAsync_Edge()
    {
        _httpHandler.ResponseFactory = req => new HttpResponseMessage(HttpStatusCode.InternalServerError);

        var dept = new Department { Id = Guid.NewGuid(), Major = 20 };
        var desk = new Desk { Id = Guid.NewGuid(), Minor = 5, Department = dept, DepartmentId = dept.Id, ExternalDeskId = "ext-fail", CompanyHeight = 950 };
        _context.Departments.Add(dept);
        _context.Desks.Add(desk);
        await _context.SaveChangesAsync();

        var result = await _service.LiftDesksByMajorMinorAsync(20, 5);

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task LiftDesksByDepartmentIdAsync_Positive()
    {
        _httpHandler.ResponseFactory = req => new HttpResponseMessage(HttpStatusCode.OK);

        var deptId = Guid.NewGuid();
        var adminEmpId = Guid.NewGuid();

        var dept = new Department { Id = deptId, Major = 1 };
        var desk = new Desk { Id = Guid.NewGuid(), DepartmentId = deptId, ExternalDeskId = "d-dept", CompanyHeight = 900 };
        var admin = new Admin { Id = Guid.NewGuid(), EmployeeId = adminEmpId, Departments = new List<Department> { dept } };
        var emp = new Employee { Id = adminEmpId, Email = "admin@test.com", Role = "admin", Admin = admin };

        _context.Departments.Add(dept);
        _context.Desks.Add(desk);
        _context.Admins.Add(admin);
        _context.Employees.Add(emp);
        await _context.SaveChangesAsync();

        var result = await _service.LiftDesksByDepartmentIdAsync(deptId, "admin@test.com");

        Assert.That(result, Is.True);
    }

    [Test]
    public async Task LiftDesksByDepartmentIdAsync_Negative()
    {
        var result = await _service.LiftDesksByDepartmentIdAsync(Guid.NewGuid(), "unknown@test.com");

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task LiftDesksByDepartmentIdAsync_Edge()
    {
        _httpHandler.ResponseFactory = req => new HttpResponseMessage(HttpStatusCode.OK);

        var deptId = Guid.NewGuid();
        var cleanerEmpId = Guid.NewGuid();

        var dept = new Department { Id = deptId, Major = 2 };
        var desk = new Desk { Id = Guid.NewGuid(), DepartmentId = deptId, ExternalDeskId = "d-cleaner", CompanyHeight = 920 };
        var emp = new Employee { Id = cleanerEmpId, Email = "cleaner@test.com", Role = "cleaner" };
        var worksIn = new WorksIn { EmployeeId = cleanerEmpId, DepartmentId = deptId };

        _context.Departments.Add(dept);
        _context.Desks.Add(desk);
        _context.Employees.Add(emp);
        _context.WorksIn.Add(worksIn);
        await _context.SaveChangesAsync();

        var result = await _service.LiftDesksByDepartmentIdAsync(deptId, "cleaner@test.com");

        Assert.That(result, Is.True);
    }
}

public class MockHttpMessageHandler : HttpMessageHandler
{
    public Func<HttpRequestMessage, HttpResponseMessage>? ResponseFactory { get; set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (ResponseFactory != null)
        {
            return Task.FromResult(ResponseFactory(request));
        }

        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("[]", Encoding.UTF8, "application/json")
        };
        return Task.FromResult(response);
    }
}
