namespace TruckYard.Models;

public enum ActivityKind { Yard, Loading }

public class YardInterval
{
    public int Id { get; set; }
    public int TruckId { get; set; }
    public ActivityKind Kind { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }
}
