namespace TruckYard.Services;

public sealed partial class DailyBackup(BackupStore store, ILogger<DailyBackup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15));
        do
        {
            try
            {
                var previous = store.State;
                store.CheckDaily(DateTime.UtcNow);
                if (previous != store.State) Completed(logger);
            }
            catch (Exception error)
            {
                Failed(logger, error);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Backup diário verificado.")]
    private static partial void Completed(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Falha no backup diário. Nova tentativa em 15 minutos.")]
    private static partial void Failed(ILogger logger, Exception error);
}
