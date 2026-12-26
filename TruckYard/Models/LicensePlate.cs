namespace TruckYard.Models;

public sealed record LicensePlate
{
    public string Display { get; }
    public string Key { get; }

    private LicensePlate(string display, string key) => (Display, Key) = (display, key);

    public static LicensePlate? Parse(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var text = input.Trim().Replace(" ", "");
        if (text.Length > 20 || text.Any(c => c != '-' && !char.IsAsciiLetterOrDigit(c))) return null;
        var display = text.ToUpperInvariant();
        var key = display.Replace("-", "");
        return key.Length == 0 ? null : new LicensePlate(display, key);
    }
}
