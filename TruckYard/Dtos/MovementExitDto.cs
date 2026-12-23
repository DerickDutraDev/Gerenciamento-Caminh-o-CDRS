using TruckYard.Models;

namespace TruckYard.Dtos;

public class MovementExitDto
{
    public int TruckId { get; set; }
    public int? ExpectedTripId { get; set; }
    public string? Notes { get; set; }
}
