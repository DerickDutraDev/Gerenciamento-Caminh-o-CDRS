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

    public async Task<Operation<Nfe>> Upload(int truckId, int? expectedTripId, Guid operationId,
        IFormFile file, int? cargoId, string? accessKey)
    {
        if (expectedTripId is null or < 0 || operationId == Guid.Empty)
            return Invalid("Informe a operação e a viagem esperada. Use zero para documento avulso.");
        if (file.Length is <= 0 or > MaxBytes)
            return Invalid("Envie um arquivo não vazio de até 10 MB.");

        var key = string.IsNullOrWhiteSpace(accessKey) ? null : accessKey.Replace(" ", "");
        if (key != null && !InvoiceKey.IsValid(key))
            return Invalid("Confira os 44 dígitos da chave de acesso da NF-e modelo 55.");
        string? recipient = null;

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
                stream.Position = 0;
                if (file.FileName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ||
                    file.ContentType.Contains("xml", StringComparison.OrdinalIgnoreCase) || LooksLikeXml(stream))
                {
                    stream.Position = 0;
                    var invoice = InvoiceReader.Read(stream);
                    if (invoice == null) return Invalid("XML inválido. Envie uma NF-e modelo 55 com chave válida.");
                    if (key != null && key != invoice.AccessKey) return Invalid("A chave informada difere do XML.");
                    key = invoice.AccessKey;
                    recipient = invoice.Recipient;
                }
            }
            var result = await db.ExecuteAsync<Nfe>(async () =>
            {
                var previous = await db.Nfes.SingleOrDefaultAsync(n => n.OperationId == operationId);
                if (previous != null)
                {
                    if (previous.TruckId != truckId || (previous.TripId ?? 0) != expectedTripId || previous.ContentHash != hash ||
                        previous.CargoId != cargoId || previous.AccessKey != key)
                        return Conflict("Esta operação já foi registrada com outros dados.");
                    return previous;
                }
                if (await db.Trucks.FindAsync(truckId) == null) return Missing();
                var tripId = await db.OpenTripIdAsync(truckId);
                if (!Trip.MatchesExpected(expectedTripId, tripId))
                    return Conflict("A viagem mudou. Atualize o painel antes de enviar o documento.");
                if (cargoId.HasValue && !await db.Cargos.AnyAsync(c =>
                    c.Id == cargoId && c.TruckId == truckId && c.TripId == tripId))
                    return Conflict("A carga não pertence a este caminhão e a esta viagem.");
                if (await Duplicate(key, hash) is Failure duplicate) return duplicate;

                var document = new Nfe
                {
                    FileName = Path.GetFileName(file.FileName), FilePath = storedName, TruckId = truckId,
                    CargoId = cargoId, AccessKey = key, Recipient = recipient,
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

    internal async Task<Failure?> Duplicate(string? key, string hash)
    {
        if (key != null && await db.Nfes.AnyAsync(n => n.AccessKey == key))
            return Conflict("Já existe uma NF-e com esta chave de acesso.");
        if (await db.Nfes.AnyAsync(n => n.ContentHash == hash) || await LegacyFileExists(hash))
            return Conflict("Este arquivo já foi anexado. Confira os documentos existentes.");

        return null;
    }

    internal async Task<string> Store(IFormFile file, List<string> created)
    {
        Directory.CreateDirectory(folder);
        var name = Guid.NewGuid().ToString("N");
        var path = Path.Combine(folder, name);
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        created.Add(path);
        await file.CopyToAsync(stream);
        return name;
    }

    public async Task<byte[]?> Read(Nfe note, CancellationToken token)
    {
        try
        {
            var path = StoredFile.Resolve(folder, note.FilePath);
            await using var file = File.OpenRead(path);
            if (file.Length is <= 0 or > MaxBytes) return null;
            var bytes = new byte[file.Length];
            await file.ReadExactlyAsync(bytes, token);
            if (note.ContentHash != null && Convert.ToHexString(SHA256.HashData(bytes)) != note.ContentHash)
                return null;
            return bytes;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool LooksLikeXml(Stream stream)
    {
        using var reader = new StreamReader(stream, leaveOpen: true);
        int value;
        do { value = reader.Read(); } while (value >= 0 && char.IsWhiteSpace((char)value));
        return value == '<';
    }

    private async Task<bool> LegacyFileExists(string hash)
    {
        var names = await db.Nfes.Where(n => n.ContentHash == null).Select(n => n.FilePath).ToListAsync();
        foreach (var name in names)
        {
            var path = StoredFile.Resolve(folder, name);
            if (!File.Exists(path)) continue;
            await using var stream = File.OpenRead(path);
            if (Convert.ToHexString(await SHA256.HashDataAsync(stream)) == hash) return true;
        }
        return false;
    }
}
