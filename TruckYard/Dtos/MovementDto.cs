using TruckYard.Models;

namespace TruckYard.Dtos;

public class MovementDto
{
    public int Id { get; set; }
    public int TruckId { get; set; }
    public string? Plate { get; set; }
    public string Type { get; set; } = "";
    public DateTime Timestamp { get; set; }
    public string? Notes { get; set; }

    public static MovementDto From(Movement movement) => new()
    {
        Id = movement.Id,
        TruckId = movement.TruckId,
        Plate = movement.Plate ?? movement.Truck?.Plate,
        Type = movement.Type.ToString(),
        Timestamp = movement.Timestamp,
        Notes = movement.Notes
    };
}
