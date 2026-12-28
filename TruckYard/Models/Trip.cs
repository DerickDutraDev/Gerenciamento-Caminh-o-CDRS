namespace TruckYard.Models;

public class Trip
{
    public int Id { get; set; }
    public Guid Version { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? OperationId { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string? RequestHash { get; set; }
    public int TruckId { get; set; }
    public string Origin { get; set; } = "";
    public string Destination { get; set; } = "";
    public int? DepartureOdometerKm { get; set; }
    public int? StartKm { get; set; }
    public int? EndKm { get; set; }
    public string? DriverAtDeparture { get; set; }
    public DateTime? DepartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    public DateTime? CancelledAt { get; private set; }
    internal string? Reason { get; private set; }

    public static (string Origin, string Destination) RouteKey(string origin, string destination) =>
        (StopKey(origin), StopKey(destination));

    public static string StopKey(string stop) => stop.Trim().ToUpperInvariant();

    public static bool MatchesExpected(int? expectedId, int? openId) =>
        !expectedId.HasValue || expectedId == (openId ?? 0);

    public string? ExplainDelay(DateTime now, string? reason)
    {
        if (DepartedAt == null || ExpectedReturnAt == null || ExpectedReturnAt >= now) return null;
        return SetReason(reason, "Informe o motivo do atraso.");
    }

    public string? Cancel(DateTime now, string? reason)
    {
        if (DepartedAt != null || CompletedAt != null || CancelledAt != null)
            return "Somente viagens planejadas podem ser canceladas.";
        var error = SetReason(reason, "Informe o motivo do cancelamento.");
        if (error == null) CancelledAt = now;
        return error;
    }

    private string? SetReason(string? reason, string missing)
    {
        if (string.IsNullOrWhiteSpace(reason)) return missing;
        if (reason.Trim().Length > 500) return "O motivo deve ter até 500 caracteres.";
        Reason = reason.Trim();
        return null;
    }

    public DateTime? ExpectedReturnAt { get; set; }
    public bool EstimatedFromHistory { get; set; }

    public void EstimateReturn(IEnumerable<TimeSpan> durations)
    {
        if (ExpectedReturnAt.HasValue || DepartedAt is not DateTime departure) return;
        var times = durations.Where(d => d > TimeSpan.Zero).Order().ToArray();
        if (times.Length == 0) return;
        var middle = times.Length / 2;
        var median = times.Length % 2 == 1
            ? times[middle]
            : times[middle - 1] + (times[middle] - times[middle - 1]) / 2;
        ExpectedReturnAt = departure + median;
        EstimatedFromHistory = true;
    }

    internal void ApplyMovement(MovementType type, DateTime timestamp)
    {
        if (type == MovementType.Exit)
            DepartedAt = timestamp;
        else if (type == MovementType.Entry && DepartedAt.HasValue)
            CompletedAt = timestamp;
    }
}
