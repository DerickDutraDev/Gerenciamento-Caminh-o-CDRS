
namespace TruckYard.Dtos;

public class RegisterMovementDto
{
    public int TruckId { get; set; }
    public int? ExpectedDriverId { get; set; }
    public int? ExpectedTripId { get; set; }
    public string? ExpectedStatus { get; set; }
    public string? DelayReason { get; set; }
    public string? Notes { get; set; }
}
