using TruckYard.Data;

namespace TruckYard.Services;

public enum FailureKind { Invalid, Conflict, Missing }

public sealed record Failure(FailureKind Kind, string Message, string? Code = null)
{
    public static Failure Invalid(string message, string? code = null) => new(FailureKind.Invalid, message, code);
    public static Failure Conflict(string message) => new(FailureKind.Conflict, message);
    public static Failure Missing(string message = "Caminhão não encontrado.") => new(FailureKind.Missing, message);
}

public sealed class Operation<T> where T : class
{
    private Operation(T value) => Value = value;
    private Operation(Failure failure) => Failure = failure;

    public T? Value { get; }
    public Failure? Failure { get; }

    public static implicit operator Operation<T>(T value) => new(value);
    public static implicit operator Operation<T>(Failure failure) => new(failure);
}

internal static class YardTransaction
{
    public static async Task<Operation<T>> ExecuteAsync<T>(this AppDbContext db, Func<Task<Operation<T>>> action)
        where T : class
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        try
        {
            var result = await action();
            if (result.Failure == null)
            {
                await db.SaveChangesAsync();
                await transaction.CommitAsync();
            }
            else
            {
                db.ChangeTracker.Clear();
            }
            return result;
        }
        catch
        {
            db.ChangeTracker.Clear();
            throw;
        }
    }
}
