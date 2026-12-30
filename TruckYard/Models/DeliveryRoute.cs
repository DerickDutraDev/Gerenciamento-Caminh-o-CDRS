using System.Globalization;
using System.Text;

namespace TruckYard.Models;

public sealed record PlannedLoad(string Destination, decimal WeightKg);
public sealed record DeliveryStop(string City, decimal WeightKg, int Loads, int? Group, decimal? FromPreviousKm,
    int[] InvoiceIndexes);
public sealed record DeliveryRoute(List<DeliveryStop> Stops, bool Located)
{
    public const int NearbyKm = 30;

    public static DeliveryRoute Suggest(string origin, string destination, IEnumerable<PlannedLoad> existing,
        IReadOnlyList<PlannedLoad>? invoices = null)
    {
        var final = Municipality.Key(destination);
        var notes = (invoices ?? []).Select((load, index) => (City: Municipality.Key(load.Destination), index))
            .ToLookup(item => item.City, item => item.index);
        var pending = existing.Concat(invoices ?? []).GroupBy(l => Municipality.Key(l.Destination))
            .OrderBy(g => g.Key == final)
            .Select(g => new DeliveryStop(g.First().Destination.Trim(), g.Sum(l => l.WeightKg),
                g.Count(), null, null, notes[g.Key].ToArray())).ToList();
        var start = Municipality.Find(origin);
        var end = Municipality.Find(destination);
        if (start == null || end == null || pending.Count > 100) return new(pending, false);
        var locations = pending.ToDictionary(stop => stop.City, stop => Municipality.Find(stop.City), StringComparer.Ordinal);
        if (locations.Values.Any(point => point == null)) return new(pending, false);

        var ordered = new List<DeliveryStop>();
        var previous = start;
        var anchor = start;
        var zone = 0;
        while (pending.Count > 0)
        {
            var next = pending.Count == 1 ? pending[0] : pending.Where(s => locations[s.City] != end)
                .MinBy(s => previous.DistanceTo(locations[s.City]!))!;
            var point = locations[next.City]!;
            if (zone == 0 || anchor.DistanceTo(point) > NearbyKm)
            {
                zone++;
                anchor = point;
            }
            ordered.Add(next with { Group = zone, FromPreviousKm = decimal.Round((decimal)previous.DistanceTo(point), 1) });
            previous = point;
            pending.Remove(next);
        }
        return new(ordered, true);
    }
}

internal sealed record Municipality(string Name, double Latitude, double Longitude)
{
    private static readonly Dictionary<string, Municipality> Index = Load();

    public static Municipality? Find(string name) => Index.GetValueOrDefault(Normalize(name));
    public static string Key(string name) => Find(name)?.Name ?? Trip.StopKey(name);

    private static string Normalize(string name)
    {
        var words = name.Split('/', StringSplitOptions.TrimEntries);
        var text = string.Join('/', words).Normalize(NormalizationForm.FormD);
        return string.Concat(text.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark))
            .ToUpperInvariant();
    }

    private static Dictionary<string, Municipality> Load()
    {
        using var reader = new StreamReader(typeof(Municipality).Assembly.GetManifestResourceStream("Municipalities.csv")!);
        var cities = new List<Municipality>();
        while (reader.ReadLine() is string line)
        {
            var fields = line.Split(';');
            cities.Add(new(fields[0], double.Parse(fields[1], CultureInfo.InvariantCulture),
                double.Parse(fields[2], CultureInfo.InvariantCulture)));
        }
        var index = cities.ToDictionary(c => Normalize(c.Name), StringComparer.Ordinal);
        foreach (var group in cities.GroupBy(c => Normalize(c.Name.Split('/')[0])))
            if (group.Count() == 1) index.Add(group.Key, group.First());
        return index;
    }

    public double DistanceTo(Municipality other)
    {
        const double radians = Math.PI / 180;
        var lat = Math.Sin((Latitude - other.Latitude) * radians / 2);
        var lon = Math.Sin((Longitude - other.Longitude) * radians / 2);
        var a = lat * lat + Math.Cos(Latitude * radians) * Math.Cos(other.Latitude * radians) * lon * lon;
        return 12742 * Math.Asin(Math.Sqrt(Math.Min(1, a)));
    }
}
