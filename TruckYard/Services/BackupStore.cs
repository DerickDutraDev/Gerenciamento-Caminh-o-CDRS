using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace TruckYard.Services;

public sealed class BackupStore(string database, string uploads, string root)
{
    private const string DatabaseFile = "truckyard.db";
    private const string Manifest = "manifest.json";

    public static BackupStore FromConfiguration(IConfiguration config, string contentRoot)
    {
        var file = new SqliteConnectionStringBuilder(config.GetConnectionString("DefaultConnection")).DataSource;
        var folder = config["BackupDirectory"] ?? throw new InvalidOperationException("Configure BackupDirectory.");
        return new BackupStore(Path.GetFullPath(file), Path.Combine(contentRoot, "uploads"), folder);
    }

    public string? Create(bool daily, DateTime utc)
    {
        var name = daily ? "daily-" + utc.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
            : "manual-" + Guid.NewGuid().ToString("N");
        var destination = Path.Combine(root, name);
        if (daily && File.Exists(Path.Combine(destination, Manifest))) return null;
        Directory.CreateDirectory(root);
        var staging = Directory.CreateDirectory(Path.Combine(root, ".pending-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var copy = Path.Combine(staging, DatabaseFile);
            using (var source = Connect(database, SqliteOpenMode.ReadOnly))
            using (var target = Connect(copy, SqliteOpenMode.ReadWriteCreate))
            {
                if (daily && Scalar(source, "SELECT count(*) FROM AspNetUsers") == "0") return null;
                source.BackupDatabase(target);
                Scalar(target, "PRAGMA journal_mode=DELETE");
            }
            var files = ReadFiles(copy);
            var hashes = new Dictionary<string, string> { [DatabaseFile] = Hash(copy) };
            var folder = Path.Combine(staging, "uploads");
            Directory.CreateDirectory(folder);
            foreach (var (file, expected) in files)
            {
                var path = Path.Combine(folder, file);
                File.Copy(StoredFile.Resolve(uploads, file), path);
                var hash = Hash(path);
                if (expected != null && hash != expected)
                    throw new InvalidDataException("Conteúdo do anexo divergente.");
                hashes.Add("uploads/" + file, hash);
            }
            File.WriteAllText(Path.Combine(staging, Manifest), JsonSerializer.Serialize(hashes));
            Publish(staging, destination);
            if (daily) Prune();
            return destination;
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    private static void Publish(string staging, string destination)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                Directory.Move(staging, destination);
                return;
            }
            catch (IOException error) when (OperatingSystem.IsWindows() && attempt < 3 &&
                (error.HResult & 0xffff) is 5 or 32 or 33 && !Directory.Exists(destination))
            {
                // No Windows, um arquivo recém-gravado pode bloquear a renomeação da pasta.
                Thread.Sleep(50 << attempt);
            }
        }
    }

    public void Restore(string source)
    {
        var parent = Path.GetDirectoryName(Path.GetFullPath(database))!;
        if (Directory.Exists(parent) && Directory.EnumerateFileSystemEntries(parent).Any() ||
            Directory.Exists(uploads) && Directory.EnumerateFileSystemEntries(uploads).Any())
            throw new InvalidOperationException("Restaure apenas em volumes de dados e anexos vazios.");

        var files = Verify(source);
        Directory.CreateDirectory(parent);
        Directory.CreateDirectory(uploads);
        foreach (var file in files)
            File.Copy(Path.Combine(source, "uploads", file), Path.Combine(uploads, file));
        File.Copy(Path.Combine(source, DatabaseFile), database);
    }

    public static List<string> Verify(string source)
    {
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(
            File.ReadAllText(StoredFile.Resolve(source, Manifest))) ?? throw new InvalidDataException("Manifesto inválido.");
        var copy = StoredFile.Resolve(source, DatabaseFile);
        Check(copy, hashes.GetValueOrDefault(DatabaseFile));
        var files = ReadFiles(copy);
        foreach (var (file, expected) in files)
        {
            var hash = hashes.GetValueOrDefault("uploads/" + file);
            if (expected != null && hash != expected) throw new InvalidDataException("Anexo divergente.");
            Check(StoredFile.Resolve(Path.Combine(source, "uploads"), file), hash);
        }

        return files.Select(item => item.File).ToList();
    }

    public BackupState State { get; private set; } = new("pending", null);

    public void CheckDaily(DateTime now)
    {
        try
        {
            var folder = Create(true, now) ?? Path.Combine(root, "daily-" + now.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
            if (!File.Exists(Path.Combine(folder, Manifest))) return;
            if (State.VerifiedAt?.Date == now.Date && State.Status == "verified") return;
            Verify(folder);
            State = new("verified", now);
        }
        catch
        {
            State = new("failed", State.VerifiedAt);
            throw;
        }
    }

    private static SqliteConnection Connect(string path, SqliteOpenMode mode)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = mode, Pooling = false
        }.ToString());
        db.Open();
        return db;
    }

    private static string? Scalar(SqliteConnection db, string sql)
    {
        using var command = db.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static List<(string File, string? Hash)> ReadFiles(string path)
    {
        using var db = Connect(path, SqliteOpenMode.ReadOnly);
        if (Scalar(db, "PRAGMA integrity_check") != "ok" ||
            Scalar(db, "SELECT count(*) FROM pragma_foreign_key_check") != "0")
            throw new InvalidDataException("Falha de integridade no banco.");
        using var command = db.CreateCommand();
        command.CommandText = "SELECT FilePath, ContentHash FROM Nfes";
        using var rows = command.ExecuteReader();
        var files = new List<(string, string?)>();
        while (rows.Read())
        {
            var file = rows.GetString(0);
            if (file is "" or "." or ".." || file != Path.GetFileName(file) || file.Contains('\\'))
                throw new InvalidDataException("Nome de anexo inválido.");
            files.Add((file, rows.IsDBNull(1) ? null : rows.GetString(1)));
        }
        return files;
    }

    private static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static void Check(string file, string? expected)
    {
        if (Hash(file) != expected) throw new InvalidDataException("Cópia incompleta ou corrompida.");
    }

    private void Prune()
    {
        var older = new DirectoryInfo(root).EnumerateDirectories("daily-????????")
            .Where(d => DateOnly.TryParseExact(d.Name[6..], "yyyyMMdd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out _) && File.Exists(Path.Combine(d.FullName, Manifest)))
            .OrderByDescending(d => d.Name, StringComparer.Ordinal).Skip(7).ToArray();
        foreach (var folder in older) folder.Delete(recursive: true);
    }
}

public sealed record BackupState(string Status, DateTime? VerifiedAt);
