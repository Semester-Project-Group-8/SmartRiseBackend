using Microsoft.EntityFrameworkCore;
using Backend.Services;
using Backend.Database;
using Backend.Workers;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using Backend.Models;
using Hangfire;
using Hangfire.PostgreSql;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers()
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles);
builder.Services.AddScoped<LoginService>();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services.AddScoped<DeskService>();
builder.Services.AddHostedService<DeskHeartbeatMonitor>();
builder.Services.AddScoped<PasswordService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<DepartmentService>();
builder.Services.AddHttpClient<Backend.Clients.DeskClient>();
builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(builder.Configuration.GetConnectionString("Database")));
builder.Services.AddHostedService<DeskSyncWorker>();
builder.Services.AddScoped<ReturnHeightJobScheduler>();
builder.Services.AddHangfire(config =>
    config.UsePostgreSqlStorage(options =>
        options.UseNpgsqlConnection(
            builder.Configuration.GetConnectionString("DefaultConnection"))));
builder.Services.AddScoped<ReturnHeightJob>();

builder.Services.AddHangfireServer();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            
            ValidIssuer = "SmartRiseBackEnd",
            ValidAudience = "SmartRiseFrontEnd",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("TokenSecurityPasscode123456789_32chars"))
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy.WithOrigins("http://localhost:5173")
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseCors("AllowFrontend");

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// TODO: Remove before release
//
// Seed data to db if nonexistent.
//
// Login details:
// -Admin:
//   Email:     admin@smartrise.com
//   Password   Admin123
//
// -Employee:
//   Email:     employee@smartrise.com
//   Password   Employee123
//
// -Cleaner:
//   Email:     cleaner@smartrise.com
//   Password   Cleaner123
using (var scope = app.Services.CreateScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var passwordService = scope.ServiceProvider.GetRequiredService<PasswordService>();
    var deskService = scope.ServiceProvider.GetRequiredService<DeskService>();

    try
    {
        await dbContext.Database.CanConnectAsync();

        // Automatically sync desks from API on startup
        await deskService.SyncDesksAsync();

        if (!await dbContext.Employees.AnyAsync())
        {
            var adminEmp = new Employee
            {
                Id = Guid.NewGuid(),
                Name = "Admin User",
                Email = "admin@smartrise.com",
                DateOfBirth = new DateOnly(1990, 1, 1),
                AccountStatus = "active",
                Role = "admin"
            };
            adminEmp.PasswordHash = passwordService.HashPassword(adminEmp, "Admin123");

            var adminRecord = new Admin
            {
                Id = Guid.NewGuid(),
                EmployeeId = adminEmp.Id,
                Employee = adminEmp
            };

            var departments = new List<Department>();
            for (int i = 1; i <= 5; i++)
            {
                departments.Add(new Department
                {
                    Id = Guid.NewGuid(),
                    Major = 100 + i,
                    StartTime = new TimeOnly(8, 0),
                    EndTime = new TimeOnly(16, 0),
                    AdminId = adminRecord.Id
                });
            }

            var employeeEmp = new Employee
            {
                Id = Guid.NewGuid(),
                Name = "Test Employee",
                Email = "employee@smartrise.com",
                DateOfBirth = new DateOnly(1995, 5, 15),
                AccountStatus = "active",
                Role = "default"
            };
            employeeEmp.PasswordHash = passwordService.HashPassword(employeeEmp, "Employee123");

            var cleanerEmp = new Employee
            {
                Id = Guid.NewGuid(),
                Name = "Test Cleaner",
                Email = "cleaner@smartrise.com",
                DateOfBirth = new DateOnly(1992, 8, 20),
                AccountStatus = "active",
                Role = "cleaner"
            };
            cleanerEmp.PasswordHash = passwordService.HashPassword(cleanerEmp, "Cleaner123");

            var worksIn = new WorksIn
            {
                EmployeeId = cleanerEmp.Id,
                DepartmentId = departments[0].Id,
                StartTime = new TimeOnly(6, 0),
                EndTime = new TimeOnly(8, 0)
            };

            var desks = await dbContext.Desks.ToListAsync();
            int deskIndex = 0;
            foreach (var dept in departments)
            {
                if (deskIndex < desks.Count)
                {
                    desks[deskIndex].DepartmentId = dept.Id;
                    desks[deskIndex].Minor = deskIndex + 1;

                    if (deskIndex == 0)
                    {
                        desks[deskIndex].EmployeeId = employeeEmp.Id;
                    }
                    deskIndex++;
                }
            }

            var ticket1 = new Ticket
            {
                Id = Guid.NewGuid(),
                Title = "Desk Height Stuck",
                Description_Text = "Desk 1 does not adjust height properly.",
                EmployeeId = employeeEmp.Id,
                DeskId = desks.FirstOrDefault()?.Id
            };

            dbContext.Employees.Add(adminEmp);
            dbContext.Admins.Add(adminRecord);
            dbContext.Departments.AddRange(departments);
            dbContext.Employees.Add(employeeEmp);
            dbContext.Employees.Add(cleanerEmp);
            dbContext.WorksIn.Add(worksIn);
            if (ticket1.DeskId != null)
            {
                dbContext.Tickets.Add(ticket1);
            }

            await dbContext.SaveChangesAsync();
            var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
            logger.LogInformation("Successfully synced desks from API, seeded 5 departments, test users (Admin, Employee, Cleaner), and assigned desks/departments.");
        }
    }
    catch (Exception ex)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred while syncing desks and seeding the database.");
    }
}

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider
        .GetRequiredService<AppDbContext>();

    var scheduler = scope.ServiceProvider
        .GetRequiredService<ReturnHeightJobScheduler>();

    var departments = await db.Departments.ToListAsync();

    foreach (var department in departments)
    {
        scheduler.ScheduleDepartment(department);
    }
}

app.Run();
