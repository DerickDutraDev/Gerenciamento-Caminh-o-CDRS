using System.ComponentModel.DataAnnotations;

namespace TruckYard.Models;

public class Truck
{
    public int Id { get; set; }
    public Guid Version { get; set; }

    [Required]
    public string Plate { get; set; } = null!;

    public string Model { get; set; } = "";

    public int? DriverId { get; set; }
    public Driver? Driver { get; set; }
    public decimal? CapacityKg { get; set; }
    public int? OdometerKm { get; set; }
    public int? NextServiceKm { get; set; }

    public string DriverName { get; set; } = "";

    public TruckStatus Status { get; set; } = TruckStatus.Available;

    public bool IsInYard { get; set; }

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
        MovementType.Entry => !IsInYard && Status != TruckStatus.Maintenance,
        MovementType.Exit => IsInYard && AvailabilityConflict() == null,
        _ => false
    };

    public Movement? RegisterMovement(MovementType type, DateTime timestamp, string? notes, Trip? openTrip)
    {
        if (!CanRegister(type)) return null;

        if (openTrip != null)
        {
            if (openTrip.TruckId != Id || openTrip.CompletedAt.HasValue || openTrip.CancelledAt.HasValue)
                throw new ArgumentException("A viagem deve estar aberta para este caminhão.", nameof(openTrip));

            if (type == MovementType.Exit)
            {
                openTrip.DriverAtDeparture = Driver?.Name;
                openTrip.DepartureOdometerKm = OdometerKm;
            }
            openTrip.ApplyMovement(type, timestamp);
        }

        IsInYard = type == MovementType.Entry;
        if (IsInYard) Start(ActivityKind.Yard, timestamp);
        else Finish(ActivityKind.Yard, timestamp);
        SetStatus(IsInYard ? TruckStatus.InYard : TruckStatus.InTransit, timestamp);
        return new Movement
        {
            TruckId = Id, Type = type, Timestamp = timestamp, Notes = notes,
            Plate = Plate, DriverId = DriverId, DriverName = Driver?.Name,
            TripId = openTrip?.Id, CapacityKg = type == MovementType.Exit ? CapacityKg : null
        };
    }

    public string? StateConflict(int? expectedDriverId, string? expectedStatus)
    {
        if (expectedDriverId.HasValue && expectedDriverId != (DriverId ?? 0))
            return "O motorista mudou. Atualize a lista antes de continuar.";
        if (expectedStatus != null && expectedStatus != Status.ToString())
            return "A situação mudou. Atualize a lista antes de continuar.";
        return null;
    }

    public string? StatusConflict(TruckStatus next, bool inside)
    {
        if ((Status == TruckStatus.Maintenance || next == TruckStatus.Maintenance)
            && (Status != next || IsInYard != inside))
            return "Use a abertura ou conclusão de manutenção para alterar a disponibilidade.";
        if (!IsInYard && Status != TruckStatus.InTransit && next == TruckStatus.InTransit)
            return "Registre a entrada antes de iniciar a viagem.";
        if (Status == TruckStatus.InTransit && next != TruckStatus.InTransit && !inside)
            return "Registre o retorno antes de alterar a situação.";
        return null;
    }

    public string? AvailabilityConflict()
    {
        if (Status == TruckStatus.Maintenance) return "Conclua a manutenção antes de viajar.";
        if (OdometerKm >= NextServiceKm) return "A manutenção preventiva está vencida.";
        return null;
    }

    public string? DepartureConflict(DateOnly today)
    {
        if (AvailabilityConflict() is string error) return error;
        if (Driver == null) return "Vincule um motorista antes da saída.";
        if (Driver.LicenseExpiresOn == null) return "Informe a validade da CNH antes da saída.";
        if (Driver.LicenseExpiresOn < today) return "CNH vencida. Atualize a validade ou troque o motorista.";
        return null;
    }

    public string? TripPlanningConflict(bool hasOpenTrip)
    {
        if (AvailabilityConflict() is string error) return error;
        if (!IsInYard)
            return "O caminhão precisa estar no pátio e disponível.";

        return hasOpenTrip ? "Conclua a viagem aberta antes de planejar outra." : null;
    }
}
