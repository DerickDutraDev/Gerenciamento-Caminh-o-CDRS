namespace TruckYard.Models;

public class AuditEvent
{
    public long Id { get; set; }
    public DateTime OccurredAt { get; set; }
    public string ActorId { get; set; } = "";
    public string Actor { get; set; } = "";
    public string Action { get; set; } = "";
    public int? TruckId { get; set; }
    public string? Plate { get; set; }
    public string? PreviousPlate { get; set; }
    public int? TripId { get; set; }
    public string? Account { get; set; }
    public string? Reason { get; set; }
    public string Changes { get; set; } = "{}";
}
