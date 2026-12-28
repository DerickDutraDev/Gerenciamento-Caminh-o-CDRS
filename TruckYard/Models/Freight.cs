namespace TruckYard.Models;

public sealed class Freight
{
    public int TripId { get; set; }
    public string Customer { get; set; } = "";
    public decimal Amount { get; set; }
    public DateOnly DueDate { get; set; }
    public DateTime RecordedAt { get; set; }
}

public static class FinancialInput
{
    public static bool ValidAmount(decimal amount) =>
        amount is >= 0.01m and <= 1_000_000m && decimal.Round(amount, 2) == amount;

    public static string Normalize(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

public sealed class FreightPayment
{
    public int Id { get; set; }
    public int TripId { get; set; }
    public Guid OperationId { get; set; }
    public string Reference { get; set; } = "";
    public decimal Amount { get; set; }
    public DateTime ReceivedAt { get; set; }
}
