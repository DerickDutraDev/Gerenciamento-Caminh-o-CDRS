using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TruckYard.Models;
using TruckYard.Dtos;

namespace TruckYard.Data;

public sealed class FleetQuery(AppDbContext db)
{
    private IQueryable<Truck> TrucksWithHistory() => db.Trucks
        .AsNoTracking()
        .AsSplitQuery()
        .Include(t => t.Cargos)
        .Include(t => t.Movements);

    public async Task<IEnumerable<TruckDto>> List(bool yardOnly, CancellationToken token)
    {
        var query = TrucksWithHistory();
        if (yardOnly) query = query.Where(t => t.IsInYard);
        var trucks = await query.ToListAsync(token);
        return trucks.Select(TruckDto.From);
    }

    public async Task<TruckDto?> Find(int id, CancellationToken token)
    {
        var truck = await TrucksWithHistory().FirstOrDefaultAsync(t => t.Id == id, token);
        return truck == null ? null : TruckDto.From(truck);
    }

    public Task<object> Overview(CancellationToken token) => Project(db.Trucks.AsNoTracking()
        .OrderByDescending(t => t.LastUpdate).ThenBy(t => t.Plate), token);

    public async Task<object> Page(string scope, TruckStatus? status, string? search, int page, int size,
        CancellationToken token)
    {
        var query = Search(search).AsNoTracking();
        query = scope switch
        {
            "yard" => query.Where(t => t.IsInYard),
            "outside" => query.Where(t => !t.IsInYard && t.Status != TruckStatus.Maintenance),
            "transit" => query.Where(t => t.Status == TruckStatus.InTransit),
            _ => query
        };
        if (status.HasValue) query = query.Where(t => t.Status == status.Value);

        await db.Database.OpenConnectionAsync(token);
        try
        {
            var connection = (SqliteConnection)db.Database.GetDbConnection();
            await using var snapshot = connection.BeginTransaction(deferred: true);
            await using var read = await db.Database.UseTransactionAsync(snapshot, token);
            return await ReadPage(query, page, size, token);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private async Task<object> ReadPage(IQueryable<Truck> query, int page, int size, CancellationToken token)
    {
        var totals = await db.Trucks.GroupBy(t => 1).Select(group => new
        {
            Fleet = group.Count(),
            Yard = group.Count(t => t.IsInYard),
            Loading = group.Count(t => t.IsInYard && t.Status == TruckStatus.Loading),
            Unloading = group.Count(t => t.IsInYard && t.Status == TruckStatus.Unloading),
            Transit = group.Count(t => t.Status == TruckStatus.InTransit)
        }).SingleOrDefaultAsync(token) ?? new { Fleet = 0, Yard = 0, Loading = 0, Unloading = 0, Transit = 0 };

        var total = await query.CountAsync(token);
        var lastPage = Math.Max(1, (int)Math.Ceiling((double)total / size));
        page = Math.Min(page, lastPage);
        var items = await Project(query.OrderByDescending(t => t.LastUpdate).ThenByDescending(t => t.Id)
            .Skip((page - 1) * size).Take(size), token);
        return new { Items = items, Total = total, Page = page, Size = size, Totals = totals };
    }

    private IQueryable<Truck> Search(string? search)
    {
        if (string.IsNullOrWhiteSpace(search)) return db.Trucks;
        var name = search.Trim().ToUpperInvariant();
        var plate = LicensePlate.Parse(search)?.Key;
        if (name.All(char.IsAscii))
            return db.Trucks.FromSql($"""
                SELECT * FROM Trucks
                WHERE instr(PlateKey, {plate}) > 0 OR instr(upper(DriverName), {name}) > 0
                """);
        var connection = (SqliteConnection)db.Database.GetDbConnection();
        connection.CreateFunction("ty_upper", (string text) => text.ToUpperInvariant(), isDeterministic: true);
        return db.Trucks.FromSql($"""
            SELECT * FROM Trucks
            WHERE instr(ty_upper(DriverName), {name}) > 0
            """);
    }

    private async Task<object> Project(IQueryable<Truck> query, CancellationToken token)
    {
        var today = Driver.Today;
        return await query
            .Select(t => new
            {
                t.Id, t.Version, t.Plate, t.Model, t.DriverName, t.IsInYard, t.LastUpdate,
                t.DriverId, t.CapacityKg, t.OdometerKm, t.NextServiceKm,
                ServiceState = FleetService.ServiceState(t.OdometerKm, t.NextServiceKm),
                LicenseState = Driver.LicenseState(t.Driver == null ? null : t.Driver.LicenseExpiresOn, today),
                LicenseExpiresOn = t.Driver == null ? null : t.Driver.LicenseExpiresOn,
                Status = t.Status.ToString(),
                YardSince = t.Intervals.Where(i => i.Kind == ActivityKind.Yard && i.EndedAt == null)
                    .Select(i => (DateTime?)i.StartedAt).FirstOrDefault(),
                LoadingSince = t.Intervals.Where(i => i.Kind == ActivityKind.Loading && i.EndedAt == null)
                    .Select(i => (DateTime?)i.StartedAt).FirstOrDefault(),
                Trip = db.Trips.Where(trip => trip.TruckId == t.Id && trip.CompletedAt == null && trip.CancelledAt == null)
                    .Select(trip => new { trip.Id, trip.Version, trip.Origin, trip.Destination, trip.DepartedAt,
                        trip.ExpectedReturnAt, trip.EstimatedFromHistory })
                    .FirstOrDefault()
            }).ToListAsync(token);
    }
}
