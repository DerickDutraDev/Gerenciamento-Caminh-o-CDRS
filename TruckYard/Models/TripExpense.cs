namespace TruckYard.Models;

public sealed class TripExpense
{
    public int Id { get; set; }
    public int TripId { get; set; }
    public Guid OperationId { get; set; }
    public string Category { get; set; } = "";
    public string Receipt { get; set; } = "";
    public decimal Amount { get; set; }
    public decimal? Liters { get; set; }
    public DateTime RecordedAt { get; set; }

    public DateTime? ReversedAt { get; set; }
    public string? ReversalReason { get; set; }

    public static string? Validate(string category, decimal amount, decimal? liters)
    {
        if (category is not ("Fuel" or "Toll" or "Maintenance"))
            return "Selecione abastecimento, pedágio ou manutenção.";
        if (!FinancialInput.ValidAmount(amount))
            return "Informe de R$ 0,01 a R$ 1.000.000,00 com até duas casas decimais.";
        if (category != "Fuel")
            return liters == null ? null : "Informe litros apenas para abastecimentos.";
        if (liters is not (>= 0.001m and <= 10_000m) || decimal.Round(liters.Value, 3) != liters)
            return "Informe de 0,001 a 10.000 litros com até três casas decimais.";
        return null;
    }
}
