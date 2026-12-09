using System.ComponentModel.DataAnnotations.Schema;

namespace Backend.Models;

public class Admin
{
    public Guid Id { get; set; }
    public Guid EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public ICollection<Department> Departments { get; set; } = new List<Department>();

    // Forwarding properties from employees so that when calling Admin.Email it knows that its actually Admin.Employee.Email
    [NotMapped]
    public string Email
    {
        get => Employee?.Email ?? "";
        init
        {
            Employee ??= new Employee();
            Employee.Email = value;
        }
    }
    [NotMapped]
    public string PasswordHash
    {
        get => Employee?.PasswordHash ?? "";
        init
        {
            Employee ??= new Employee();
            Employee.PasswordHash = value;
        }
    }
    [NotMapped]
    public string Name
    {
        get => Employee?.Name ?? "";
        init
        {
            Employee ??= new Employee();
            Employee.Name = value;
        }
    }
    [NotMapped]
    public DateOnly DateOfBirth
    {
        get => Employee?.DateOfBirth ?? DateOnly.MinValue;
        init
        {
            Employee ??= new Employee();
            Employee.DateOfBirth = value;
        }
    }
}
