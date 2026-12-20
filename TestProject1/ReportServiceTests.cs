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
public class ReportServiceTests
{
    private AppDbContext _context = null!;
    private ReportService _service = null!;

    [SetUp]
    public void SetUp()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        _context = new AppDbContext(options);
        _service = new ReportService(_context, NullLogger<ReportService>.Instance);
    }

    [TearDown]
    public void TearDown()
    {
        _context.Database.EnsureDeleted();
        _context.Dispose();
    }

    [Test]
    public async Task List_Positive()
    {
        var emp = new Employee { Id = Guid.NewGuid(), Name = "Reporter", Email = "reporter@test.com" };
        var desk = new Desk { Id = Guid.NewGuid(), Minor = 10 };
        var ticket = new Ticket
        {
            Id = Guid.NewGuid(),
            Title = "Broken Desk",
            Description_Text = "Desk height motor is stuck",
            Employee = emp,
            Desk = desk
        };

        _context.Tickets.Add(ticket);
        await _context.SaveChangesAsync();

        var result = await _service.List();

        Assert.That(result, Has.Count.EqualTo(1));
        Assert.That(result[0].Employee?.Name, Is.EqualTo("Reporter"));
        Assert.That(result[0].Desk?.Minor, Is.EqualTo(10));
    }

    [Test]
    public async Task List_Negative()
    {
        var result = await _service.List();

        Assert.That(result, Is.Empty);
    }

    [Test]
    public async Task List_Edge()
    {
        var ticket = new Ticket
        {
            Id = Guid.NewGuid(),
            Title = "Anonymous Ticket",
            Description_Text = "General feedback",
            Employee = null,
            Desk = null
        };

        _context.Tickets.Add(ticket);
        await _context.SaveChangesAsync();

        var result = await _service.List();

        Assert.That(result, Has.Count.EqualTo(1));
        Assert.That(result[0].Employee, Is.Null);
        Assert.That(result[0].Desk, Is.Null);
    }

    [Test]
    public async Task Get_Positive()
    {
        var ticketId = Guid.NewGuid();
        var ticket = new Ticket
        {
            Id = ticketId,
            Title = "Network Issue",
            Description_Text = "WiFi disconnects near desk"
        };
        _context.Tickets.Add(ticket);
        await _context.SaveChangesAsync();

        var result = await _service.Get(ticketId);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Id, Is.EqualTo(ticketId));
        Assert.That(result.Title, Is.EqualTo("Network Issue"));
    }

    [Test]
    public async Task Get_Negative()
    {
        var result = await _service.Get(Guid.NewGuid());

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task Get_Edge()
    {
        var result = await _service.Get(Guid.Empty);

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task Create_Positive()
    {
        var ticket = new Ticket
        {
            Id = Guid.NewGuid(),
            Title = "New Ticket",
            Description_Text = "Created during test"
        };

        var result = await _service.Create(ticket);

        Assert.That(result, Is.Not.Null);
        var inDb = await _context.Tickets.FindAsync(ticket.Id);
        Assert.That(inDb, Is.Not.Null);
        Assert.That(inDb!.Title, Is.EqualTo("New Ticket"));
    }

    [Test]
    public async Task Create_Negative()
    {
        var id = Guid.NewGuid();
        var ticket1 = new Ticket { Id = id, Title = "Original" };
        var ticket2 = new Ticket { Id = id, Title = "Duplicate" };

        _context.Tickets.Add(ticket1);
        await _context.SaveChangesAsync();

        Assert.CatchAsync(async () =>
        {
            await _service.Create(ticket2);
        });
    }

    [Test]
    public async Task Create_Edge()
    {
        var time = DateTime.UtcNow.AddDays(-1);
        var ticket = new Ticket
        {
            Id = Guid.NewGuid(),
            Title = "Historical Ticket",
            Description_Text = "Past event",
            ReportTime = time
        };

        var result = await _service.Create(ticket);

        Assert.That(result, Is.Not.Null);
        Assert.That(result.ReportTime, Is.EqualTo(time));
    }

    [Test]
    public async Task Delete_Positive()
    {
        var ticketId = Guid.NewGuid();
        var ticket = new Ticket { Id = ticketId, Title = "ToDelete" };
        _context.Tickets.Add(ticket);
        await _context.SaveChangesAsync();

        var result = await _service.Delete(ticketId);

        Assert.That(result, Is.True);
        var inDb = await _context.Tickets.FindAsync(ticketId);
        Assert.That(inDb, Is.Null);
    }

    [Test]
    public async Task Delete_Negative()
    {
        var result = await _service.Delete(Guid.NewGuid());

        Assert.That(result, Is.False);
    }

    [Test]
    public async Task Delete_Edge()
    {
        var result = await _service.Delete(Guid.Empty);

        Assert.That(result, Is.False);
    }
}
