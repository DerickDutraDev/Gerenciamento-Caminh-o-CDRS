namespace TruckYard.Services;

public static class BackupCommands
{
    public static int Run(BackupStore store, string[] args, TextWriter output, TextWriter error)
    {
        try
        {
            switch (args)
            {
                case ["backup"]:
                    output.WriteLine(store.Create(daily: false, DateTime.UtcNow));
                    break;
                case ["restore", var source]:
                    store.Restore(source);
                    break;
                case ["verify", var directory]:
                    output.WriteLine($"Backup verificado. Anexos: {BackupStore.Verify(directory).Count}.");
                    break;
                default:
                    error.WriteLine("Use backup, verify <diretório> ou restore <diretório>.");
                    return 1;
            }
            return 0;
        }
        catch (Exception exception)
        {
            error.WriteLine(exception.Message);
            return 1;
        }
    }
}
