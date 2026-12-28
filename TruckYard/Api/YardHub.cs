using Microsoft.AspNetCore.SignalR;

namespace TruckYard.Api;

public sealed class YardHub : Hub { }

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
