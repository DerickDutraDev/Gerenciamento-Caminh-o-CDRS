using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using TruckYard.Services;

namespace TruckYard.Tests;

public class BackupTests : ApiTest
{
    private string Archives => Path.Combine(root.FullName, "archives");
    private string Restored => Path.Combine(root.FullName, "restored");
    private BackupStore Source => new(Path.Combine(root.FullName, "yard.db"),
        Path.Combine(root.FullName, "uploads"), Archives);
    private BackupStore Target => new(Path.Combine(Restored, "data", "yard.db"),
        Path.Combine(Restored, "uploads"), Archives);

    private async Task<string> Attach()
    {
        var truck = await RegisterVehicle("ABC1234");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("Comprovante"), "file", "nota.txt");
        var url = $"/api/nfe/upload/{truck}?expectedTripId=0&operationId={Guid.NewGuid()}";
        using var upload = await client.PostAsync(url, form);
        upload.EnsureSuccessStatusCode();
        return Path.GetFileName(Assert.Single(Directory.GetFiles(Path.Combine(root.FullName, "uploads"))));
    }

    [Fact]
    public async Task CommandsVerifyAndRestoreTheSnapshotAndRefuseToOverwrite()
    {
        var file = await Attach();
        using var output = new StringWriter();
        using var error = new StringWriter();
        Assert.Equal(0, BackupCommands.Run(Source, ["backup"], output, error));
        var path = output.ToString().Trim();
        Assert.Equal(0, BackupCommands.Run(Source, ["verify", path], output, error));
        Assert.Contains("Anexos: 1", output.ToString());
        Assert.Equal(0, BackupCommands.Run(Target, ["restore", path], output, error));
        Assert.Empty(error.ToString());
        Assert.Equal(1, BackupCommands.Run(Target, ["restore", path], output, error));
        Assert.Contains("vazios", error.ToString());
        Assert.Equal("Comprovante", await File.ReadAllTextAsync(Path.Combine(Restored, "uploads", file)));
    }

    [Fact]
    public void MissingArgumentDoesNotCreateAnyFiles()
    {
        using var error = new StringWriter();
        Assert.Equal(1, BackupCommands.Run(Source, ["verify"], TextWriter.Null, error));
        Assert.Contains("verify <diretório>", error.ToString());
        Assert.False(Directory.Exists(Archives));
    }

    [Theory]
    [InlineData(false, "verified", LogLevel.Information)]
    [InlineData(true, "failed", LogLevel.Error)]
    public async Task WorkerReportsIntegrityAndKeepsRunning(bool corrupt, string status, LogLevel level)
    {
        var file = await Attach();
        if (corrupt) await File.WriteAllTextAsync(Path.Combine(root.FullName, "uploads", file), "Alterado");
        var store = Source;
        var log = new TestLogger<DailyBackup>();
        using var worker = new DailyBackup(store, log);
        await worker.StartAsync(CancellationToken.None);
        try
        {
            var entry = await log.Entry.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(level, entry.Level);
            Assert.Equal(status, store.State.Status);
            Assert.False(worker.ExecuteTask!.IsCompleted);
            if (corrupt) Assert.Empty(Directory.EnumerateDirectories(Archives));
        }
        finally
        {
            await worker.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task RestoreIncludesOnlyDocumentsAndRowsFromTheSnapshot()
    {
        var file = await Attach();
        var path = Source.Create(false, DateTime.UtcNow)!;
        await RegisterVehicle("ABC9999");
        Target.Restore(path);
        Assert.Equal("Comprovante", await File.ReadAllTextAsync(Path.Combine(Restored, "uploads", file)));
        Assert.Throws<InvalidOperationException>(() => Target.Restore(path));
        using var db = new SqliteConnection($"Data Source={Path.Combine(Restored, "data", "yard.db")};Pooling=False");
        db.Open();
        using var query = db.CreateCommand();
        query.CommandText = "SELECT group_concat(Plate) FROM Trucks";
        Assert.Equal("ABC1234", query.ExecuteScalar());
        query.CommandText = "SELECT FilePath FROM Nfes";
        Assert.Equal(file, query.ExecuteScalar());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task DamagedBackupIsRejectedBeforeWritingToTarget(bool corruptDatabase)
    {
        var file = await Attach();
        var path = Source.Create(false, DateTime.UtcNow)!;
        var item = corruptDatabase ? Path.Combine(path, "truckyard.db") : Path.Combine(path, "uploads", file);
        await File.WriteAllTextAsync(item, "Alterado");
        Assert.Throws<InvalidDataException>(() => Target.Restore(path));
        Assert.False(Directory.Exists(Restored));
    }

    [Fact]
    public async Task MissingAttachmentDoesNotPublishPartialBackup()
    {
        var file = await Attach();
        File.Delete(Path.Combine(root.FullName, "uploads", file));
        Assert.Throws<FileNotFoundException>(() => Source.Create(false, DateTime.UtcNow));
        Assert.Empty(Directory.EnumerateDirectories(Archives));
    }

    [Fact]
    public void RetentionKeepsSevenDailyCopiesAndPreservesManualBackups()
    {
        var today = DateTime.UtcNow;
        var manual = Source.Create(false, today);
        var oldest = Source.Create(true, today);
        Assert.NotNull(oldest);
        Assert.Null(Source.Create(true, today));
        for (var day = 1; day <= 7; day++) Source.Create(true, today.AddDays(day));
        Assert.False(Directory.Exists(oldest));
        Assert.True(Directory.Exists(manual));
        Assert.Equal(7, Directory.GetDirectories(Archives, "daily-*").Length);
    }

    [Fact]
    public void DailyStatusReflectsIntegrityOfAnExistingCopyOnStartup()
    {
        var now = DateTime.UtcNow;
        var store = Source;
        store.CheckDaily(now);
        Assert.Equal("verified", store.State.Status);
        var path = Assert.Single(Directory.GetDirectories(Archives));
        Assert.Empty(BackupStore.Verify(path));
        File.WriteAllText(Path.Combine(path, "truckyard.db"), "Conteúdo alterado");
        var restarted = Source;
        Assert.Throws<InvalidDataException>(() => restarted.CheckDaily(now));
        Assert.Equal("failed", restarted.State.Status);
    }

    [Fact]
    public async Task ProbeReturnsUnavailableWhenYardSettingsAreMissing()
    {
        using var db = new SqliteConnection($"Data Source={Path.Combine(root.FullName, "yard.db")};Pooling=False");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "DELETE FROM Settings";
        command.ExecuteNonQuery();
        using var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AvailabilityProbeDoesNotRequireAnAccountOrExposeDetails()
    {
        using var anonymous = NewClient();
        var response = await anonymous.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }
}
