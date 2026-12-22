namespace TruckYard.Models;

public class Trip
{
    public int Id { get; set; }
    public int TruckId { get; set; }
    public string Origin { get; set; } = "";
    public string Destination { get; set; } = "";
    public DateTime? DepartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}
