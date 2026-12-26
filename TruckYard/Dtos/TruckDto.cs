using TruckYard.Models;

namespace TruckYard.Dtos;

public class TruckDto
{
    public int Id { get; set; }
    public Guid Version { get; set; }
    public string Plate { get; set; } = "";
    public decimal? CapacityKg { get; set; }
    public string Model { get; set; } = "";
    public int? DriverId { get; set; }
    public string DriverName { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTime? LastUpdate { get; set; }
    public bool IsInYard { get; set; }

    public List<CargoDto> Cargos { get; set; } = [];
    public List<MovementDto> Movements { get; set; } = [];

    public static TruckDto From(Truck truck) => new()
    {
        Id = truck.Id,
        Version = truck.Version,
        Plate = truck.Plate,
        CapacityKg = truck.CapacityKg,
        Model = truck.Model,
        DriverId = truck.DriverId,
        DriverName = truck.DriverName,
        Status = truck.Status.ToString(),
        IsInYard = truck.IsInYard,
        LastUpdate = truck.LastUpdate,
        Cargos = truck.Cargos.Select(CargoDto.From).ToList(),
        Movements = truck.Movements.Select(MovementDto.From).ToList()
    };
}
