using System.Diagnostics;

namespace TruckYard.Api;

public sealed class ApiMetrics
{
    private readonly Lock gate = new();
    private readonly DateTime startedAt = DateTime.UtcNow;
    private long requests, clientErrors, serverErrors, slow;
    private double totalMs, maxMs;

    public void Record(int status, double milliseconds)
    {
        lock (gate)
        {
            requests++;
            if (status >= 500) serverErrors++;
            else if (status >= 400) clientErrors++;
            if (milliseconds >= 500) slow++;
            totalMs += milliseconds;
            maxMs = Math.Max(maxMs, milliseconds);
        }
    }

    public ApiSnapshot Snapshot()
    {
        lock (gate)
        {
            return new(startedAt, requests, clientErrors, serverErrors, slow,
                requests == 0 ? 0 : Math.Round(totalMs / requests, 1), Math.Round(maxMs, 1));
        }
    }
}

public sealed record ApiSnapshot(DateTime StartedAt, long Requests, long ClientErrors,
    long ServerErrors, long Slow, double AverageMs, double MaxMs);

public sealed class MeasureApi(RequestDelegate next, ApiMetrics metrics)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var start = Stopwatch.GetTimestamp();
        try
        {
            await next(context);
            metrics.Record(context.Response.StatusCode, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            metrics.Record(500, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            throw;
        }
    }
}
