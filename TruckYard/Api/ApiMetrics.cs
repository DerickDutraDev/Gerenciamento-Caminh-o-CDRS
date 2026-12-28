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

public sealed partial class MeasureApi(RequestDelegate next, ApiMetrics metrics, ILogger<MeasureApi> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers["X-Trace-Id"] = context.TraceIdentifier;
            return Task.CompletedTask;
        });
        var start = Stopwatch.GetTimestamp();
        try
        {
            await next(context);
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var status = context.Response.StatusCode;
            metrics.Record(status, elapsed);
            if (status >= 400 || elapsed >= 500) Report(context, status, elapsed);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            metrics.Record(500, elapsed);
            Report(context, 500, elapsed);
            throw;
        }
    }

    private void Report(HttpContext context, int status, double elapsed)
    {
        var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "unknown";
        RequestEvent(logger, status >= 500 ? LogLevel.Error : LogLevel.Warning, context.TraceIdentifier,
            context.Request.Method, route, status, (long)elapsed);
    }

    [LoggerMessage(Message = "API {TraceId} {Method} {Route} {Status} {ElapsedMs}ms")]
    private static partial void RequestEvent(ILogger logger, LogLevel level, string traceId,
        string method, string route, int status, long elapsedMs);
}
