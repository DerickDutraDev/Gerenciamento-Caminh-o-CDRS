using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace TruckYard.Security;

public static class RequestLimits
{
    public static void AddRequestLimits(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(Partition);
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var delay))
                    context.HttpContext.Response.Headers.RetryAfter =
                        Math.Max(1, Math.Ceiling(delay.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
                return ValueTask.CompletedTask;
            };
        });
    }

    private static RateLimitPartition<string> Partition(HttpContext context)
    {
        var request = context.Request;
        if (!request.Path.StartsWithSegments("/api")) return RateLimitPartition.GetNoLimiter("other");

        var ip = context.Connection.RemoteIpAddress?.ToString() ?? "local";
        if (request.RouteValues["controller"] is "Session" && request.RouteValues["action"] is "Login" or "CreateAdmin" or "Recover")
            return Window("access:" + ip, 12);

        var user = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (request.RouteValues["action"] is "ChangePassword" or "IssueRecovery")
            return Window("credentials:" + (user ?? ip), 5);
        var key = user == null ? "ip:" + ip : "user:" + user;
        return HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method)
            ? Window("read:" + key, 300)
            : Window("write:" + key, 90);
    }

    private static RateLimitPartition<string> Window(string key, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits, Window = TimeSpan.FromMinutes(1), QueueLimit = 0
        });
}
