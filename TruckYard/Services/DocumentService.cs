using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Models;
using static TruckYard.Services.Failure;

namespace TruckYard.Services;

public sealed class DocumentService(AppDbContext db, IWebHostEnvironment environment)
{
    private readonly string folder = Path.Combine(environment.ContentRootPath, "uploads");
    public const int MaxBytes = 10 * 1024 * 1024;

    public async Task<Operation<Nfe>> Upload(int truckId, int? expectedTripId, Guid operationId, IFormFile file)
    {
        if (expectedTripId is null or < 0 || operationId == Guid.Empty)
            return Invalid("Informe a operação e a viagem esperada. Use zero para documento avulso.");
        if (file.Length is <= 0 or > MaxBytes)
            return Invalid("Envie um arquivo não vazio de até 10 MB.");

        Directory.CreateDirectory(folder);
        var storedName = Guid.NewGuid().ToString("N");
        var path = Path.Combine(folder, storedName);
        var keep = false;
        try
        {
            string hash;
            await using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite))
            {
                await file.CopyToAsync(stream);
                stream.Position = 0;
                hash = Convert.ToHexString(await SHA256.HashDataAsync(stream));
            }
            var result = await db.ExecuteAsync<Nfe>(async () =>
            {
                var previous = await db.Nfes.SingleOrDefaultAsync(n => n.OperationId == operationId);
                if (previous != null)
                {
                    if (previous.TruckId != truckId || (previous.TripId ?? 0) != expectedTripId || previous.ContentHash != hash)
                        return Conflict("Esta operação já foi registrada com outros dados.");
                    return previous;
                }
                if (await db.Trucks.FindAsync(truckId) == null) return Missing();
                var tripId = await db.OpenTripIdAsync(truckId);
                if (!Trip.MatchesExpected(expectedTripId, tripId))
                    return Conflict("A viagem mudou. Atualize o painel antes de enviar o documento.");
                if (await db.Nfes.AnyAsync(n => n.ContentHash == hash) || await LegacyFileExists(hash))
                    return Conflict("Este arquivo já foi anexado. Confira os documentos existentes.");

                var document = new Nfe
                {
                    FileName = Path.GetFileName(file.FileName), FilePath = storedName, TruckId = truckId,
                    TripId = tripId, OperationId = operationId, ContentHash = hash
                };
                db.Nfes.Add(document);
                return document;
            });
            keep = result.Value?.FilePath == storedName;
            return result;
        }
        finally
        {
            if (!keep) File.Delete(path);
        }
    }

    private async Task<bool> LegacyFileExists(string hash)
    {
        var names = await db.Nfes.Where(n => n.ContentHash == null).Select(n => n.FilePath).ToListAsync();
        foreach (var name in names)
        {
            var path = Path.Combine(folder, name);
            if (!File.Exists(path)) continue;
            await using var stream = File.OpenRead(path);
            if (Convert.ToHexString(await SHA256.HashDataAsync(stream)) == hash) return true;
        }
        return false;
    }
}
