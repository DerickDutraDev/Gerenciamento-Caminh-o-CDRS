using System.ComponentModel.DataAnnotations;

namespace TruckYard.Models;

public class Truck
{
    public int Id { get; set; }

    [Required]
    public string Plate { get; set; } = null!;

    public string Model { get; set; } = "";

    public string DriverName { get; set; } = "";

    public TruckStatus Status { get; set; } = TruckStatus.Available;

    public bool IsInYard { get; set; } = false;

    public DateTime? LastUpdate { get; set; }

    public ICollection<Cargo> Cargos { get; set; } = new List<Cargo>();
    public ICollection<Movement> Movements { get; set; } = new List<Movement>();
    public ICollection<Nfe> NFes { get; set; } = new List<Nfe>();

    public static bool TryParseStatus(string value, out TruckStatus status) =>
        Enum.TryParse(value, ignoreCase: true, out status) && Enum.IsDefined(status) && !value.Contains(',');

    public static bool PresenceFor(TruckStatus status, bool current) => status switch
    {
        TruckStatus.InTransit => false,
        TruckStatus.InYard or TruckStatus.Loading or TruckStatus.Unloading => true,
        _ => current
    };

    public Movement? ChangeStatus(TruckStatus status, bool? presence, DateTime now, Trip? trip)
    {
        var inside = PresenceFor(status, presence ?? IsInYard);
        Movement? movement = null;
        if (inside != IsInYard)
        {
            var type = inside ? MovementType.Entry : MovementType.Exit;
            movement = RegisterMovement(type, now, "Alteração de situação", trip);
        }

        Status = status;
        LastUpdate = now;
        return movement;
    }

    public bool CanRegister(MovementType type) => type switch
    {
        MovementType.Entry => !IsInYard,
        MovementType.Exit => IsInYard,
        _ => false
    };

    public Movement? RegisterMovement(MovementType type, DateTime timestamp, string? notes, Trip? openTrip)
    {
        if (!CanRegister(type)) return null;

        if (openTrip != null)
        {
            if (openTrip.TruckId != Id || openTrip.CompletedAt.HasValue)
                throw new ArgumentException("A viagem deve estar aberta para este caminhão.", nameof(openTrip));

            openTrip.ApplyMovement(type, timestamp);
        }

        IsInYard = type == MovementType.Entry;
        Status = IsInYard ? TruckStatus.InYard : TruckStatus.InTransit;
        LastUpdate = timestamp;
        return new Movement { TruckId = Id, Type = type, Timestamp = timestamp, Notes = notes };
    }

    public string? TripPlanningConflict(bool hasOpenTrip)
    {
        if (!IsInYard || Status == TruckStatus.Maintenance)
            return "O caminhão precisa estar no pátio e disponível.";

        return hasOpenTrip ? "Conclua a viagem aberta antes de planejar outra." : null;
    }
}
