using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace TruckYard.Data;

internal static class ReadSnapshot
{
    public static async Task<T> ReadAsync<T>(this AppDbContext db, Func<Task<T>> query, CancellationToken token)
    {
        await db.Database.OpenConnectionAsync(token);
        try
        {
            var connection = (SqliteConnection)db.Database.GetDbConnection();
            await using var snapshot = connection.BeginTransaction(deferred: true);
            await using var read = await db.Database.UseTransactionAsync(snapshot, token);
            return await query();
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
