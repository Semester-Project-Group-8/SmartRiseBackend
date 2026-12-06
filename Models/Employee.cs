namespace Backend.Models;

public class Employee
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public DateOnly DateOfBirth { get; set; }
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string AccountStatus { get; set; } = "";
    public string Role { get; set; } = "";
    public Desk? Desk { get; set; }
    public Admin? Admin { get; set; }
    public ICollection<Ticket> Tickets { get; set; } = new List<Ticket>();
    public ICollection<WorksIn> WorksIn { get; set; } = new List<WorksIn>();
}