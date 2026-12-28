using Microsoft.Extensions.Logging;

namespace TruckYard.Tests;

internal sealed class TestLogger<T> : ILogger<T>
{
    public TaskCompletionSource<(LogLevel Level, string Message)> Entry { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter) => Entry.TrySetResult((logLevel, formatter(state, exception)));
}
