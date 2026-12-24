namespace TruckYard.Models;

public class Trip
{
    public int Id { get; set; }
    public int TruckId { get; set; }
    public string Origin { get; set; } = "";
    public string Destination { get; set; } = "";
    public DateTime? DepartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }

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
