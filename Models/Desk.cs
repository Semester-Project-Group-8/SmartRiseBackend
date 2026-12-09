namespace Backend.Models;

public class Desk
{
    public Guid Id { get; set; }
    public int? Minor { get; set; }
    public string ExternalDeskId { get; set; } = string.Empty;
    public float PreferredHeight { get; set; } = 1.0f;//Sitting height
    public float SecondHeight { get; set; } = 1.0f;
    public float CompanyHeight { get; set; } = 1.0f;
    public DateTime? LastBeaconSeenAt { get; set; }
    public Guid? EmployeeId { get; set; }
    public Guid? DepartmentId { get; set; }
    public Employee? Employee { get; set; }
    public Department? Department { get; set; }
    public ICollection<Ticket> Tickets { get; set; } = new List<Ticket>();
}

