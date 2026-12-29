namespace TruckYard.Models;

public class Nfe
{
    public Guid? OperationId { get; set; }
    public string? ImportHash { get; set; }
    public decimal? GrossKg { get; set; }
    public decimal? NetKg { get; set; }
    public long? Volumes { get; set; }
    public string? Carrier { get; set; }
    public string? ContentHash { get; set; }
    public int? CargoId { get; set; }
    public string? AccessKey { get; set; }
    public string? Recipient { get; set; }
    public int? TripId { get; set; }
    public Trip? Trip { get; set; }
    public int Id { get; set; }

    public string FileName { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore]
    public string FilePath { get; set; } = "";
    public DateTime UploadDate { get; set; } = DateTime.UtcNow;

    public int TruckId { get; set; }
    public Truck Truck { get; set; } = null!;
}
