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

    public ICollection<YardInterval> Intervals { get; set; } = [];

    public void StartTracking(DateTime now)
    {
        if (IsInYard) Start(ActivityKind.Yard, now);
        if (Status == TruckStatus.Loading) Start(ActivityKind.Loading, now);
    }

    private void Start(ActivityKind kind, DateTime now) =>
        Intervals.Add(new YardInterval { Kind = kind, StartedAt = now });

    private void Finish(ActivityKind kind, DateTime now)
    {
        var active = Intervals.SingleOrDefault(i => i.Kind == kind && i.EndedAt == null);
        if (active != null) active.EndedAt = now;
    }

    private void SetStatus(TruckStatus next, DateTime now)
    {
        if (Status != next)
        {
            if (Status == TruckStatus.Loading) Finish(ActivityKind.Loading, now);
            if (next == TruckStatus.Loading) Start(ActivityKind.Loading, now);
            Status = next;
        }
        LastUpdate = now;
    }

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

        SetStatus(status, now);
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
            if (openTrip.TruckId != Id || openTrip.CompletedAt.HasValue || openTrip.CancelledAt.HasValue)
                throw new ArgumentException("A viagem deve estar aberta para este caminhão.", nameof(openTrip));

            openTrip.ApplyMovement(type, timestamp);
        }

        IsInYard = type == MovementType.Entry;
        if (IsInYard) Start(ActivityKind.Yard, timestamp);
        else Finish(ActivityKind.Yard, timestamp);
        SetStatus(IsInYard ? TruckStatus.InYard : TruckStatus.InTransit, timestamp);
        return new Movement { TruckId = Id, Type = type, Timestamp = timestamp, Notes = notes };
    }

    public string? TripPlanningConflict(bool hasOpenTrip)
    {
        if (!IsInYard || Status == TruckStatus.Maintenance)
            return "O caminhão precisa estar no pátio e disponível.";

        return hasOpenTrip ? "Conclua a viagem aberta antes de planejar outra." : null;
    }
}
