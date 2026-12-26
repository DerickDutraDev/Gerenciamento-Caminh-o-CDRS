namespace TruckYard.Dtos;

public class NfeDto
{
    public int Id { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public DateTime UploadDate { get; set; }
    public int? CargoId { get; set; }
    public string? AccessKey { get; set; }
    public string? Recipient { get; set; }
    public int? TripId { get; set; }
    public int TruckId { get; set; }
}
