using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Logging;
using TruckYard.Api;

namespace TruckYard.Tests;

public class MonitoringTests
{
    [Fact]
    public async Task UnexpectedErrorIsCountedOnceAndLoggedWithoutRequestValues()
    {
        var metrics = new ApiMetrics();
        var log = new TestLogger<MeasureApi>();
        var error = new InvalidOperationException("private details");
        var middleware = new MeasureApi(_ => Task.FromException(error), metrics, log);
        var context = new DefaultHttpContext { TraceIdentifier = "test-trace" };
        context.Request.Method = "GET";
        context.Request.Path = "/api/trucks/ABC1234";
        context.Request.QueryString = new QueryString("?search=private");
        context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask,
            RoutePatternFactory.Parse("/api/trucks/{id}"), 0, null, null));

        Assert.Same(error, await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(context)));
        var snapshot = metrics.Snapshot();
        Assert.Equal(1, snapshot.Requests);
        Assert.Equal(1, snapshot.ServerErrors);
        var entry = await log.Entry.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains("test-trace GET /api/trucks/{id} 500", entry.Message);
        Assert.DoesNotContain("ABC1234", entry.Message);
        Assert.DoesNotContain("private", entry.Message);
    }

    [Fact]
    public async Task ClientDisconnectDoesNotCountAsServerFailure()
    {
        var metrics = new ApiMetrics();
        var log = new TestLogger<MeasureApi>();
        var context = new DefaultHttpContext { RequestAborted = new CancellationToken(true) };
        var middleware = new MeasureApi(c => Task.FromCanceled(c.RequestAborted), metrics, log);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => middleware.InvokeAsync(context));
        Assert.Equal(0, metrics.Snapshot().Requests);
        Assert.False(log.Entry.Task.IsCompleted);
    }
}
