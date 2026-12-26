
namespace TruckYard.Dtos;

public class RegisterMovementDto : ITruckExpectation
{
    public Guid? OperationId { get; set; }
    public Guid? ExpectedVersion { get; set; }
    public int TruckId { get; set; }
    public int? ExpectedDriverId { get; set; }
    public int? ExpectedTripId { get; set; }
    public string? ExpectedStatus { get; set; }
    public string? DelayReason { get; set; }
    public string? Notes { get; set; }
}
