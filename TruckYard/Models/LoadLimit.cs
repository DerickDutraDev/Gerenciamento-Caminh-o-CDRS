namespace TruckYard.Models;

public static class LoadLimit
{
    public const decimal MaximumKg = 1_000_000m;

    public static bool Valid(decimal value) =>
        value is >= 0.01m and <= MaximumKg && decimal.Round(value, 2) == value;

    public static bool Fits(decimal? capacity, IEnumerable<decimal> weights, decimal additional = 0)
    {
        var remaining = capacity ?? 0;
        foreach (var weight in weights)
        {
            if (!Valid(weight) || weight > remaining) return false;
            remaining -= weight;
        }
        return additional >= 0 && additional <= remaining;
    }
}
