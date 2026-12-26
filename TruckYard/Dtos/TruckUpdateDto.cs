namespace TruckYard.Dtos;

public class TruckUpdateDto : ITruckExpectation
{
    public Guid? ExpectedVersion { get; set; }
    public string? Plate { get; set; }
    public decimal? CapacityKg { get; set; }
    public string? Model { get; set; }
    public int? ExpectedTripId { get; set; }
    public int? ExpectedDriverId { get; set; }
    public int? DriverId { get; set; }
    public string? DriverName { get; set; }
    public string? Status { get; set; }
    public string? DelayReason { get; set; }
    public string? ExpectedStatus { get; set; }
    public bool? IsInYard { get; set; }
}
