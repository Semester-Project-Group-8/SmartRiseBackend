using Backend.Models;
using Backend.Models.DeskApi;
using Backend.Database;
using Backend.Clients;
using Microsoft.EntityFrameworkCore;
using Backend.Models.Login;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Backend.Services;

public class LoginService
{
    private readonly ILogger<LoginService> _logger;
    private readonly AppDbContext _dbContext;
    private readonly PasswordService _passwordService;
    public LoginService(ILogger<LoginService> logger, AppDbContext dbContext, PasswordService passwordService)
    {
        _logger = logger;
        _dbContext = dbContext;
        _passwordService = passwordService;
    }

    public async Task<LoginResponse?> Login(LoginRequest request)
    {
        var employee = await _dbContext.Employees
            .Include(e => e.Admin)
            .FirstOrDefaultAsync(e => e.Email == request.UserMail);

        if (employee == null)
        {
            _logger.LogWarning($"Login failed: User with email {request.UserMail} not found.");
            return null;
        }

        if (!_passwordService.VerifyPassword(employee, employee.PasswordHash, request.Password))
        {
            _logger.LogInformation($"User {request.UserMail} login failed: incorrect password.");
            return null;
        }

        string role = employee.Role?.ToLowerInvariant() switch
        {
            "admin" => "Admin",
            "cleaner" => "Cleaner",
            _ => "Employee"
        };

        _logger.LogInformation($"{role} {request.UserMail} logged in successfully.");
        return new LoginResponse
        {
            Token = GenerateJwtToken(request.UserMail, role),
            Id = employee.Id,
        };
    }

    private string GenerateJwtToken(string email, string role)
    {
        var securityKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("TokenSecurityPasscode123456789_32chars")); 
        var credentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, email),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new Claim(ClaimTypes.Role, role)
        };

        var token = new JwtSecurityToken(
            issuer: "SmartRiseBackEnd", 
            audience: "SmartRiseFrontEnd",
            claims: claims,
            expires: DateTime.UtcNow.AddMonths(2),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
