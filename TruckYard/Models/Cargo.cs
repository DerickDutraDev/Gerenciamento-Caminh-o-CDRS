using System.ComponentModel.DataAnnotations;

namespace TruckYard.Models;

public class Cargo
{
    public Guid? OperationId { get; set; }
    public string? Lot { get; set; }
    public string? Destination { get; set; }
    public string? Outcome { get; private set; }
    public decimal? DeliveredKg { get; private set; }
    public string? DeliveryReason { get; private set; }
    public DateTime? ReleasedAt { get; set; }
    public DateTime? RecordedAt { get; private set; }

    public int? TripId { get; set; }
    public Trip? Trip { get; set; }
    public int Id { get; set; }

    [Required]
    public string Description { get; set; } = "";

    public decimal WeightKg { get; set; }

    public int? TruckId { get; set; }
    public Truck? Truck { get; set; }

    public string? RecordDelivery(string outcome, decimal deliveredKg, string? reason, DateTime now)
    {
        var valid = outcome switch
        {
            "Delivered" => deliveredKg == WeightKg,
            "Partial" => LoadLimit.Valid(deliveredKg) && deliveredKg < WeightKg,
            "Refused" or "Returned" => deliveredKg == 0,
            _ => false
        };
        if (!valid) return "O peso entregue deve corresponder ao resultado escolhido.";
        if (outcome != "Delivered" && string.IsNullOrWhiteSpace(reason))
            return "Informe o motivo da ocorrência.";
        if (reason?.Length > 500) return "O motivo deve ter até 500 caracteres.";
        if (Outcome != null) return "A entrega já foi registrada.";
        Outcome = outcome;
        DeliveredKg = deliveredKg;
        DeliveryReason = reason;
        RecordedAt = now;
        return null;
    }
}
