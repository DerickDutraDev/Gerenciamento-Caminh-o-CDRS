namespace TruckYard.Models;

public class Driver
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public DateOnly? LicenseExpiresOn { get; set; }
    public Truck? Truck { get; set; }

    public static string LicenseState(DateOnly? expiration, DateOnly today)
    {
        if (expiration == null) return "Missing";
        if (expiration < today) return "Expired";
        return expiration <= today.AddDays(30) ? "Expiring" : "Valid";
    }

    private static readonly TimeZoneInfo YardZone = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    public static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, YardZone));
}
