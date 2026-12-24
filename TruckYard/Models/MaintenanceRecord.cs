namespace TruckYard.Models;

public class MaintenanceRecord
{
    public int Id { get; set; }
    public int TruckId { get; set; }
    public string Kind { get; set; } = "";
    public string Description { get; set; } = "";
    public int? StartKm { get; set; }
    public int? EndKm { get; set; }
    public int? NextServiceKm { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
}
