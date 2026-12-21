using System;
using System.Threading.Tasks;
using Backend.Database;
using Backend.Models;
using Backend.Models.Login;
using Backend.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace TestProject1;

[TestFixture]
public class LoginServiceTests
{
    private AppDbContext _context = null!;
    private PasswordService _passwordService = null!;
    private LoginService _service = null!;

    [SetUp]
    public void SetUp()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        _context = new AppDbContext(options);
        _passwordService = new PasswordService();
        _service = new LoginService(
            NullLogger<LoginService>.Instance,
            _context,
            _passwordService);
    }

    [TearDown]
    public void TearDown()
    {
        _context.Database.EnsureDeleted();
        _context.Dispose();
    }

    [Test]
    public async Task Login_Positive()
    {
        var rawPassword = "Password123!";
        var emp = new Employee
        {
            Id = Guid.NewGuid(),
            Email = "user@smartrise.com",
            Name = "John Doe",
            Role = "admin"
        };
        emp.PasswordHash = _passwordService.HashPassword(emp, rawPassword);

        _context.Employees.Add(emp);
        await _context.SaveChangesAsync();

        var request = new LoginRequest
        {
            UserMail = "user@smartrise.com",
            Password = rawPassword
        };

        var result = await _service.Login(request);

        Assert.That(result, Is.Not.Null);
        Assert.That(result!.Token, Is.Not.Null.And.Not.Empty);
    }

    [Test]
    public async Task Login_Negative()
    {
        var request = new LoginRequest
        {
            UserMail = "nonexistent@smartrise.com",
            Password = "Password123!"
        };

        var result = await _service.Login(request);

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task Login_IncorrectPassword_ReturnsNull()
    {
        var employee = new Employee
        {
            Id = Guid.NewGuid(),
            Email = "existing@smartrise.com",
            Name = "Existing User",
            Role = "default"
        };
        employee.PasswordHash = _passwordService.HashPassword(employee, "CorrectPassword123!");
        _context.Employees.Add(employee);
        await _context.SaveChangesAsync();

        var result = await _service.Login(new LoginRequest
        {
            UserMail = employee.Email,
            Password = "WrongPassword123!"
        });

        Assert.That(result, Is.Null);
    }

    [Test]
    public async Task Login_Edge()
    {
        var rawPassword = "Password123!";
        var emp = new Employee
        {
            Id = Guid.NewGuid(),
            Email = "cleaner@smartrise.com",
            Name = "Jane Cleaner",
            Role = "ClEaNeR"
        };
        emp.PasswordHash = _passwordService.HashPassword(emp, rawPassword);

        _context.Employees.Add(emp);
        await _context.SaveChangesAsync();

        var request = new LoginRequest
        {
            UserMail = "cleaner@smartrise.com",
            Password = rawPassword
        };

        var result = await _service.Login(request);

        Assert.That(result, Is.Not.Null);
        var token = new System.IdentityModel.Tokens.Jwt.JwtSecurityToken(result!.Token);
        Assert.That(token.Payload[System.Security.Claims.ClaimTypes.Role], Is.EqualTo("Cleaner"));
    }
}
