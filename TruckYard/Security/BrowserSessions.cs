using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.SignalR;

namespace TruckYard.Security;

public sealed class BrowserSessions
{
    private const string ClaimName = "truckyard:session";
    private readonly Lock gate = new();
    private readonly Dictionary<Guid, Entry> entries = [];

    private sealed record Entry(string UserId, string Device, DateTimeOffset StartedAt, DateTimeOffset ExpiresAt)
    {
        public HashSet<HubCallerContext> Connections { get; } = [];
    }

    public static Guid Current(ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(ClaimName), out var id) ? id : Guid.Empty;

    public void Start(CookieSigningInContext context)
    {
        var identity = (ClaimsIdentity)context.Principal!.Identity!;
        var userId = identity.FindFirst(ClaimTypes.NameIdentifier)!.Value;
        var id = Guid.NewGuid();
        var device = Describe(context.Request.Headers.UserAgent.ToString());
        lock (gate)
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var expired in entries.Where(p => p.Value.ExpiresAt <= now).Select(p => p.Key).ToList())
                Remove(expired);
            Remove(Current(context.HttpContext.User));
            entries.Add(id, new(userId, device, now, context.Properties.ExpiresUtc!.Value));
        }
        identity.AddClaim(new Claim(ClaimName, id.ToString()));
    }

    public bool Active(ClaimsPrincipal principal)
    {
        lock (gate)
            return entries.TryGetValue(Current(principal), out var entry) &&
                entry.UserId == principal.FindFirstValue(ClaimTypes.NameIdentifier) &&
                entry.ExpiresAt > DateTimeOffset.UtcNow;
    }

    public object List(string userId, Guid current)
    {
        lock (gate)
            return entries.Where(p => p.Value.UserId == userId && p.Value.ExpiresAt > DateTimeOffset.UtcNow)
                .Select(p => new { Id = p.Key, p.Value.Device, p.Value.StartedAt, p.Value.ExpiresAt, Current = p.Key == current })
                .OrderByDescending(s => s.Current).ThenByDescending(s => s.StartedAt).ToList();
    }

    public void End(string userId, Guid id)
    {
        lock (gate)
            if (entries.TryGetValue(id, out var entry) && entry.UserId == userId) Remove(id);
    }

    public void EndAll(string userId)
    {
        lock (gate)
            foreach (var id in entries.Where(p => p.Value.UserId == userId).Select(p => p.Key).ToList()) Remove(id);
    }

    public void Connect(HubCallerContext connection)
    {
        lock (gate)
        {
            if (connection.User == null || !Active(connection.User)) connection.Abort();
            else entries[Current(connection.User)].Connections.Add(connection);
        }
    }

    public void Disconnect(HubCallerContext connection)
    {
        lock (gate)
            if (connection.User != null && entries.TryGetValue(Current(connection.User), out var entry))
                entry.Connections.Remove(connection);
    }

    private void Remove(Guid id)
    {
        if (!entries.Remove(id, out var entry)) return;
        foreach (var connection in entry.Connections) connection.Abort();
    }

    private static string Describe(string agent)
    {
        var browser = agent.Contains("Edg/", StringComparison.Ordinal) ? "Edge" :
            agent.Contains("Firefox/", StringComparison.Ordinal) ? "Firefox" :
            agent.Contains("Chrome/", StringComparison.Ordinal) ? "Chrome" :
            agent.Contains("Safari/", StringComparison.Ordinal) ? "Safari" : "Navegador";
        var system = agent.Contains("Android", StringComparison.Ordinal) ? "Android" :
            agent.Contains("iPhone", StringComparison.Ordinal) || agent.Contains("iPad", StringComparison.Ordinal) ? "iOS" :
            agent.Contains("Windows", StringComparison.Ordinal) ? "Windows" :
            agent.Contains("Macintosh", StringComparison.Ordinal) ? "macOS" :
            agent.Contains("Linux", StringComparison.Ordinal) ? "Linux" : "Sistema não identificado";
        return browser + " · " + system;
    }
}
