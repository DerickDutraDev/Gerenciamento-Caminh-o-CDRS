using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Dtos;
using TruckYard.Models;
using static TruckYard.Services.Failure;

namespace TruckYard.Services;

public sealed record InvoiceRow(string Hash, string Description, string Destination, decimal WeightKg);
public sealed record ImportRequest(Guid OperationId, int TruckId, Guid ExpectedVersion,
    int? ExpectedTripId, Guid? ExpectedTripVersion, string Origin, string Destination, InvoiceRow[] Rows);
public sealed record PreviewFile(string Name, string Hash, InvoiceInfo Invoice);
public sealed record PlannedRoute(int Id, Guid Version, string Origin, string Destination);
public sealed record Candidate(int Id, Guid Version, string Plate, decimal AvailableKg, PlannedRoute? Trip);
public sealed record ImportPreview(PreviewFile[] Files, List<Candidate> Trucks);
public sealed record ImportReceipt(int TripId, int Count);

public sealed class InvoiceImportService(AppDbContext db, DocumentService documents, TripService trips, CargoService cargo)
{
    private static async Task<Operation<PreviewFile[]>> Inspect(List<IFormFile> files)
    {
        if (files.Count is < 1 or > 10 || files.Sum(f => f.Length) > DocumentService.MaxBytes)
            return Invalid("Selecione de 1 a 10 arquivos XML, com até 10 MB no total.");
        var batch = new List<PreviewFile>();
        var keys = new HashSet<string>();
        foreach (var file in files)
        {
            await using var stream = file.OpenReadStream();
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(stream));
            stream.Position = 0;
            var invoice = InvoiceReader.Read(stream);
            var name = Path.GetFileName(file.FileName);
            if (invoice == null) return Invalid($"Confira o XML de NF-e e os pesos em {name}.");
            if (!keys.Add(invoice.AccessKey)) return Conflict("A mesma NF-e aparece duas vezes na seleção.");
            batch.Add(new PreviewFile(name, hash, invoice));
        }
        return batch.ToArray();
    }

    private async Task<Failure?> Duplicate(PreviewFile[] batch)
    {
        foreach (var file in batch)
            if (await documents.Duplicate(file.Invoice.AccessKey, file.Hash) is Failure duplicate) return duplicate;
        return null;
    }

    public async Task<Operation<ImportPreview>> Preview(List<IFormFile> files)
    {
        var result = await Inspect(files);
        if (result.Value is not { } batch) return result.Failure!;
        if (await Duplicate(batch) is Failure duplicate) return duplicate;

        var plans = await db.OpenTrips.AsNoTracking().ToDictionaryAsync(t => t.TruckId);
        var loads = await db.Cargos.Where(c => c.ReleasedAt == null)
            .Select(c => new { c.TruckId, c.TripId, c.WeightKg }).ToListAsync();
        var weights = loads.ToLookup(c => c.TruckId);
        var candidates = new List<Candidate>();
        var trucks = await db.Trucks.AsNoTracking().Where(t => t.IsInYard && t.CapacityKg != null)
            .OrderBy(t => t.Plate).ToListAsync();
        foreach (var truck in trucks)
        {
            var trip = plans.GetValueOrDefault(truck.Id);
            if (trip?.DepartedAt != null || truck.TripPlanningConflict(false) != null) continue;
            var current = weights[truck.Id].Where(c => c.TripId == null || c.TripId == trip?.Id);
            var remaining = truck.CapacityKg!.Value - current.Sum(c => c.WeightKg);
            if (remaining <= 0) continue;
            candidates.Add(new Candidate(truck.Id, truck.Version, truck.Plate, remaining,
                trip == null ? null : new PlannedRoute(trip.Id, trip.Version, trip.Origin, trip.Destination)));
        }
        return new ImportPreview(batch, candidates);
    }

    public async Task<Operation<ImportReceipt>> Confirm(List<IFormFile> files, ImportRequest? request)
    {
        if (request == null || request.OperationId == Guid.Empty || request.ExpectedTripId is null or < 0 ||
            request.Rows == null || request.Rows.Length != files.Count) return OperationRequest.InvalidContext();
        var result = await Inspect(files);
        if (result.Value is not { } batch) return result.Failure!;
        var hash = OperationRequest.Hash(new { request, files = batch.Select(f => new { f.Name, f.Hash }) });
        var created = new List<string>();
        var committed = false;
        try
        {
            var receipt = await db.ExecuteAsync<ImportReceipt>(async () =>
            {
                var prior = await db.Nfes.SingleOrDefaultAsync(n => n.OperationId == request.OperationId);
                if (prior != null)
                {
                    if (prior.ImportHash != hash || prior.TripId == null) return OperationRequest.Reused();
                    return new ImportReceipt(prior.TripId.Value, batch.Length);
                }
                if (await Duplicate(batch) is Failure duplicate) return duplicate;
                var route = await ResolveTrip(request, batch);
                if (route.Value is not { } trip) return route.Failure!;
                for (var i = 0; i < batch.Length; i++)
                {
                    var file = batch[i];
                    var invoice = file.Invoice;
                    var added = await RegisterLoad(trip, file, request.Rows[i]);
                    if (added.Value is not { } load) return added.Failure!;
                    await db.SaveChangesAsync();
                    db.Nfes.Add(new Nfe
                    {
                        OperationId = i == 0 ? request.OperationId : Guid.NewGuid(), ImportHash = hash,
                        TruckId = trip.TruckId, TripId = trip.Id, CargoId = load.Id, ContentHash = file.Hash,
                        FileName = file.Name, FilePath = await documents.Store(files[i], created),
                        AccessKey = invoice.AccessKey, Recipient = invoice.Recipient, Carrier = invoice.Carrier,
                        Volumes = invoice.Volumes, NetKg = invoice.NetKg, GrossKg = invoice.GrossKg
                    });
                }
                return new ImportReceipt(trip.Id, batch.Length);
            });
            committed = receipt.Value != null;
            return receipt;
        }
        finally
        {
            if (!committed)
                foreach (var path in created) File.Delete(path);
        }
    }

    private async Task<Operation<Cargo>> RegisterLoad(Trip trip, PreviewFile file, InvoiceRow? row)
    {
        var invoice = file.Invoice;
        if (row == null || row.Hash != file.Hash) return OperationRequest.Changed();
        if ((invoice.WeightKg is decimal weight && row.WeightKg != weight) || row.WeightKg < invoice.MinimumKg)
            return Invalid($"Confira o peso bruto de {file.Name}. O peso deve respeitar os volumes do XML.");
        if (string.IsNullOrWhiteSpace(row.Destination)) return Invalid("Informe o destino de cada carga.");

        return await cargo.Register(new CargoCreateDto
        {
            OperationId = Guid.NewGuid(), TruckId = trip.TruckId, ExpectedTripId = trip.Id,
            Lot = "NF-" + invoice.AccessKey, Description = row.Description ?? "",
            Destination = row.Destination, WeightKg = row.WeightKg
        });
    }

    private async Task<Operation<Trip>> ResolveTrip(ImportRequest request, PreviewFile[] batch)
    {
        var truck = await db.Trucks.FindAsync(request.TruckId);
        if (truck == null) return Missing();
        if (OperationRequest.CheckVersion(request.ExpectedVersion, truck.Version) is Failure stale) return stale;
        var plate = LicensePlate.Parse(truck.Plate)?.Key;
        if (batch.Any(f => f.Invoice.Plate is string value && LicensePlate.Parse(value)?.Key != plate))
            return Conflict("A placa da NF-e difere da placa do caminhão. Confira as notas selecionadas.");
        if (request.ExpectedTripId == 0)
        {
            var plan = new Plan(request.Origin ?? "", request.Destination ?? "",
                OperationId: Guid.NewGuid(), ExpectedVersion: request.ExpectedVersion);
            var added = await trips.PlanTrip(truck.Id, plan);
            if (added.Value != null) await db.SaveChangesAsync();
            return added;
        }

        if (truck.TripPlanningConflict(false) is string error) return Conflict(error);
        var trip = await db.OpenTripsFor(truck.Id).SingleOrDefaultAsync();
        if (trip == null || trip.Id != request.ExpectedTripId || trip.Version != request.ExpectedTripVersion ||
            trip.DepartedAt != null || trip.Origin != request.Origin || trip.Destination != request.Destination)
            return OperationRequest.Changed();
        return trip;
    }
}
