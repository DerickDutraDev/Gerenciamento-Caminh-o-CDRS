using TruckYard.Models;

namespace TruckYard.Dtos;

public class CargoDto
{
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
        Description = cargo.Description,
        WeightKg = cargo.WeightKg
    };
}
