using TruckYard.Models;

namespace TruckYard.Dtos;

public class CargoDto
{
    public string? Destination { get; set; }
    public string? Outcome { get; set; }
    public decimal? DeliveredKg { get; set; }
    public decimal? ReturnedKg { get; set; }
    public string? DeliveryReason { get; set; }
    public DateTime? ReleasedAt { get; set; }
    public DateTime? RecordedAt { get; set; }
    public int Id { get; set; }
    public string? Lot { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal WeightKg { get; set; }
    public int? TripId { get; set; }
    public int? TruckId { get; set; }

    public static CargoDto From(Cargo cargo) => new()
    {
        Id = cargo.Id,
        TruckId = cargo.TruckId,
        TripId = cargo.TripId,
        Lot = cargo.Lot,
        Destination = cargo.Destination,
        Outcome = cargo.Outcome,
        DeliveredKg = cargo.DeliveredKg,
        ReturnedKg = cargo.WeightKg - cargo.DeliveredKg,
        DeliveryReason = cargo.DeliveryReason,
        RecordedAt = cargo.RecordedAt,
        ReleasedAt = cargo.ReleasedAt,
        Description = cargo.Description,
        WeightKg = cargo.WeightKg
    };
}
