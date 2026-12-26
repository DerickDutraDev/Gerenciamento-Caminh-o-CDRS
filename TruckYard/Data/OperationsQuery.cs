using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TruckYard.Models;

namespace TruckYard.Data;

public sealed class OperationsQuery(AppDbContext db)
{
    private const int Size = 20;

    private sealed record Item(string Kind, int Id, int? TruckId, int? TripId, string? Plate,
        string Title, string? Detail, DateTime? At);

    public Task<object> Pending(string? kind, int page, CancellationToken token) =>
        db.ReadAsync<object>(async () =>
        {
            var rows = db.Database.SqlQuery<Item>($"""
                SELECT 'late' Kind, v.Id, v.TruckId, v.Id TripId, t.Plate,
                    v.Origin || ' → ' || v.Destination Title, v.DriverAtDeparture Detail, v.ExpectedReturnAt At
                FROM Trips v JOIN Trucks t ON t.Id = v.TruckId
                WHERE v.DepartedAt IS NOT NULL AND v.CompletedAt IS NULL AND v.CancelledAt IS NULL
                    AND v.ExpectedReturnAt < {DateTime.UtcNow}
                UNION ALL
                SELECT 'license', d.Id, t.Id, NULL, t.Plate, d.Name, d.LicenseExpiresOn, NULL
                FROM Drivers d LEFT JOIN Trucks t ON t.DriverId = d.Id
                WHERE d.LicenseExpiresOn IS NULL OR d.LicenseExpiresOn < {Driver.Today}
                UNION ALL
                SELECT 'maintenance', t.Id, t.Id, NULL, t.Plate, t.Model, m.Description, m.StartedAt
                FROM Trucks t LEFT JOIN Maintenance m ON m.TruckId = t.Id AND m.FinishedAt IS NULL
                WHERE t.Status = {(int)TruckStatus.Maintenance} OR t.OdometerKm >= t.NextServiceKm
                UNION ALL
                SELECT 'delivery', c.Id, t.Id, v.Id, t.Plate, c.Description,
                    coalesce(nullif(c.Destination, ''), v.Destination), v.DepartedAt
                FROM Cargos c JOIN Trips v ON v.Id = c.TripId JOIN Trucks t ON t.Id = v.TruckId
                WHERE c.TruckId = v.TruckId AND v.DepartedAt IS NOT NULL
                    AND v.CancelledAt IS NULL AND c.Outcome IS NULL
                """);
            var counts = await rows.GroupBy(i => i.Kind).Select(g => new { Kind = g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Kind, g => g.Count, token);
            if (kind != null) rows = rows.Where(i => i.Kind == kind);
            var total = kind == null ? counts.Values.Sum() : counts.GetValueOrDefault(kind);
            var ordered = rows.OrderByDescending(i => i.Kind == "late").ThenBy(i => i.At == null)
                .ThenBy(i => i.At).ThenBy(i => i.Kind).ThenBy(i => i.Id);
            return await Page(ordered, page, total, token, counts);
        }, token);

    public Task<object> Search(string term, int page, CancellationToken token) =>
        db.ReadAsync<object>(async () =>
        {
            var connection = (SqliteConnection)db.Database.GetDbConnection();
            connection.CreateFunction("ty_upper", (string text) => text.ToUpperInvariant(), isDeterministic: true);
            var name = term.ToUpperInvariant();
            var plate = LicensePlate.Parse(term)?.Key;
            var rows = db.Database.SqlQuery<Item>($"""
                SELECT 'truck' Kind, t.Id, t.Id TruckId, NULL TripId, t.Plate, t.Model Title,
                    t.DriverName Detail, NULL At
                FROM Trucks t
                WHERE instr(t.PlateKey, {plate}) > 0 OR instr(ty_upper(t.Model), {name}) > 0
                UNION ALL
                SELECT 'driver', d.Id, t.Id, NULL, t.Plate, d.Name, NULL, NULL
                FROM Drivers d LEFT JOIN Trucks t ON t.DriverId = d.Id
                WHERE instr(ty_upper(d.Name), {name}) > 0
                UNION ALL
                SELECT 'trip', v.Id, v.TruckId, v.Id, t.Plate, v.Origin || ' → ' || v.Destination,
                    v.DriverAtDeparture, v.DepartedAt
                FROM Trips v JOIN Trucks t ON t.Id = v.TruckId
                WHERE instr(ty_upper(v.Origin), {name}) > 0 OR instr(ty_upper(v.Destination), {name}) > 0
                    OR '#' || v.Id = {name} OR cast(v.Id AS TEXT) = {name}
                UNION ALL
                SELECT 'document', n.Id, n.TruckId, n.TripId, t.Plate, n.FileName, n.Recipient, n.UploadDate
                FROM Nfes n JOIN Trucks t ON t.Id = n.TruckId
                WHERE instr(ty_upper(n.FileName), {name}) > 0 OR instr(n.AccessKey, {name}) > 0
                    OR instr(ty_upper(coalesce(n.Recipient, '')), {name}) > 0
                """);
            var ordered = rows.OrderByDescending(i => i.Kind == "truck").ThenBy(i => i.Kind)
                .ThenByDescending(i => i.Id);
            return await Page(ordered, page, await rows.CountAsync(token), token);
        }, token);

    public Task<object?> History(int truckId, int page, CancellationToken token) =>
        db.ReadAsync<object?>(async () =>
        {
            var plate = await db.Trucks.Where(t => t.Id == truckId).Select(t => t.Plate).SingleOrDefaultAsync(token);
            if (plate == null) return null;
            var rows = db.Database.SqlQuery<Item>($"""
                SELECT CASE WHEN m.Type = {(int)MovementType.Exit} THEN 'exit' ELSE 'entry' END Kind,
                    m.Id, m.TruckId, m.TripId, m.Plate, coalesce(v.Origin || ' → ' || v.Destination, m.Plate, {plate}) Title,
                    m.DriverName Detail, m.Timestamp At
                FROM Movements m LEFT JOIN Trips v ON v.Id = m.TripId WHERE m.TruckId = {truckId}
                UNION ALL
                SELECT 'cancel', Id, TruckId, Id, NULL, Origin || ' → ' || Destination, NULL, CancelledAt
                FROM Trips WHERE TruckId = {truckId} AND CancelledAt IS NOT NULL
                UNION ALL
                SELECT 'deliveryResult', Id, TruckId, TripId, NULL, Description, Outcome, RecordedAt
                FROM Cargos WHERE TruckId = {truckId} AND RecordedAt IS NOT NULL
                UNION ALL
                SELECT 'document', Id, TruckId, TripId, NULL, FileName, Recipient, UploadDate
                FROM Nfes WHERE TruckId = {truckId}
                UNION ALL
                SELECT 'serviceStart', Id, TruckId, NULL, NULL, Description, NULL, StartedAt
                FROM Maintenance WHERE TruckId = {truckId} AND StartedAt IS NOT NULL
                UNION ALL
                SELECT 'serviceEnd', Id, TruckId, NULL, NULL, Description, NULL, FinishedAt
                FROM Maintenance WHERE TruckId = {truckId} AND FinishedAt IS NOT NULL
                UNION ALL
                SELECT 'loading', Id, TruckId, NULL, NULL, {plate}, NULL, StartedAt
                FROM Intervals WHERE TruckId = {truckId} AND Kind = {(int)ActivityKind.Loading}
                """);
            var ordered = rows.OrderByDescending(i => i.At).ThenBy(i => i.Kind).ThenByDescending(i => i.Id);
            return await Page(ordered, page, await rows.CountAsync(token), token, plate: plate);
        }, token);

    private static async Task<object> Page(IOrderedQueryable<Item> rows, int page, int total,
        CancellationToken token, Dictionary<string, int>? counts = null, string? plate = null)
    {
        page = Math.Min(page, Math.Max(1, (int)Math.Ceiling((double)total / Size)));
        var items = await rows.Skip((page - 1) * Size).Take(Size).ToListAsync(token);
        return new { Items = items, Total = total, Page = page, Size, Counts = counts, Plate = plate };
    }
}
