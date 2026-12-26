namespace TruckYard.Models;

public class Movement
{
    public int Id { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? OperationId { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? RequestHash { get; set; }

    public MovementType Type { get; set; }

    public DateTime Timestamp { get; set; } = DateTime.UtcNow;

    public string? Notes { get; set; }

    public int? TripId { get; set; }
    public int? DriverId { get; set; }
    public string? DriverName { get; set; }
    public string? Plate { get; set; }
    public decimal? CapacityKg { get; set; }
    public decimal? LoadedKg { get; set; }

    public int TruckId { get; set; }
    public Truck Truck { get; set; } = null!;
}
