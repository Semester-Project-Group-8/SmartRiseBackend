using Backend.Database;
using Backend.Models;
using Microsoft.EntityFrameworkCore;

namespace Backend.Services;

public class DepartmentService
{
    private readonly AppDbContext _context;
    private readonly ILogger<DepartmentService> _logger;

    public DepartmentService(AppDbContext context, ILogger<DepartmentService> logger)
    {
        _context = context;
        _logger = logger;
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

        return department;
    }
}

