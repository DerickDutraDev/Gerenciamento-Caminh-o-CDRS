namespace TruckYard.Dtos;

public class CargoCreateDto
{
    public Guid OperationId { get; set; }
    public string? Lot { get; set; }
    public string Description { get; set; } = "";
    public decimal WeightKg { get; set; }
    public int? ExpectedTripId { get; set; }
    public int TruckId { get; set; }
}
