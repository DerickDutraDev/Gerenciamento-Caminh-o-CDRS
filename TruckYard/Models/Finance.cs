namespace TruckYard.Models;

public static class YardCalendar
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    public static DateOnly Today => Date(DateTime.UtcNow);
    public static DateOnly Date(DateTime utc) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, Zone));
    public static DateTime StartOfYear(int year) => TimeZoneInfo.ConvertTimeToUtc(new DateTime(year, 1, 1), Zone);
}

public sealed record TripBalance(decimal? Freight, decimal Received, decimal Costs, bool Completed,
    DateOnly? DueDate, [property: System.Text.Json.Serialization.JsonIgnore] DateOnly Today)
{
    public decimal? Outstanding => Freight - Received;
    public bool Overdue => Outstanding > 0 && DueDate < Today;
    public decimal? Profit => Completed ? Freight - Costs : null;
    public decimal? Margin => Percentage(Profit, Freight);
    public bool Loss => Profit < 0;

    public static decimal? Percentage(decimal? profit, decimal? revenue) =>
        revenue > 0 && profit.HasValue ? decimal.Round(100m * profit.Value / revenue.Value, 2,
            MidpointRounding.AwayFromZero) : null;
}

public sealed record FinanceTotals(int Trips, int Included, int Losses, decimal Revenue, decimal Costs,
    decimal Received, decimal Outstanding, decimal Overdue)
{
    public decimal? Profit => Included > 0 ? Revenue - Costs : null;
    public decimal? Margin => TripBalance.Percentage(Profit, Revenue);

    public static FinanceTotals Calculate(IEnumerable<TripBalance> source)
    {
        var trips = source.ToList();
        var included = trips.Where(t => t.Profit.HasValue).ToList();
        return new(trips.Count, included.Count, included.Count(t => t.Loss),
            included.Sum(t => t.Freight!.Value), included.Sum(t => t.Costs),
            trips.Sum(t => t.Received), trips.Sum(t => t.Outstanding ?? 0),
            trips.Where(t => t.Overdue).Sum(t => t.Outstanding ?? 0));
    }
}
