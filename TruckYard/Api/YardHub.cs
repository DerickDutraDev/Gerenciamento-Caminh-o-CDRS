using Microsoft.AspNetCore.SignalR;
using TruckYard.Security;

namespace TruckYard.Api;

public sealed class YardHub(BrowserSessions sessions) : Hub
{
    public override Task OnConnectedAsync()
    {
        sessions.Connect(Context);
        return base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        sessions.Disconnect(Context);
        return base.OnDisconnectedAsync(exception);
    }
}

public sealed partial class YardChanges(RequestDelegate next, IHubContext<YardHub> hub, ILogger<YardChanges> log)
{
    public async Task InvokeAsync(HttpContext context)
    {
        await next(context);
        var request = context.Request;
        if (context.Response.StatusCode is < 200 or >= 300 ||
            !(HttpMethods.IsPost(request.Method) || HttpMethods.IsPut(request.Method) ||
              HttpMethods.IsDelete(request.Method))) return;
        if (request.RouteValues["controller"] is not ("Trucks" or "Movements" or "Trips" or
            "Maintenance" or "Drivers" or "Nfe" or "Cargo" or "Costs" or "Finance")) return;

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await hub.Clients.All.SendAsync("YardChanged", timeout.Token);
        }
        catch (Exception ex)
        {
            NotificationFailed(log, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Não foi possível notificar o painel da alteração confirmada.")]
    private static partial void NotificationFailed(ILogger logger, Exception exception);
}
