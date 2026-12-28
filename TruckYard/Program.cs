using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Api;
using TruckYard.Data;
using TruckYard.Security;
using TruckYard.Services;

Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
Console.OutputEncoding = Encoding.UTF8;

if (args is ["healthcheck"])
{
    Environment.ExitCode = await YardHealth.Probe();
    return;
}

var maintenance = args is ["backup", ..] or ["restore", ..] or ["verify", ..];
var recovery = args is ["recovery", ..];
var builder = WebApplication.CreateBuilder(maintenance || recovery ? [] : args);
if (recovery) builder.Logging.ClearProviders();
if (maintenance || !string.IsNullOrWhiteSpace(builder.Configuration["BackupDirectory"]))
{
    var store = BackupStore.FromConfiguration(builder.Configuration, builder.Environment.ContentRootPath);
    if (maintenance)
    {
        try
        {
            if (args is ["backup"]) Console.WriteLine(store.Create(daily: false, DateTime.UtcNow));
            else if (args is ["restore", var path]) store.Restore(path);
            else if (args is ["verify", var directory])
                Console.WriteLine($"Backup verificado. Anexos: {BackupStore.Verify(directory).Count}.");
            else throw new ArgumentException("Use backup, verify <diretório> ou restore <diretório>.");
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            Environment.ExitCode = 1;
        }
        return;
    }
    builder.Services.AddSingleton(store);
    builder.Services.AddHostedService<DailyBackup>();
}
builder.Services.AddHealthChecks().AddCheck<YardHealth>("database");

builder.Services.AddControllersWithViews(options =>
    {
        options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
        options.Filters.Add<ApiProblems>();
    })
    .ConfigureApiBehaviorOptions(options => options.SuppressMapClientErrors = true)
    .AddJsonOptions(opts =>
    {
        opts.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSingleton<ApiMetrics>();
builder.Services.AddSignalR();
builder.Services.AddSwaggerGen();
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services.AddDataProtection()
    .SetApplicationName("TruckYard")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, "data", "keys")));
builder.Services.AddHttpContextAccessor();
builder.Services.AddYardSecurity();
builder.Services.AddScoped<AccountRecovery>();
builder.Services.AddRequestLimits();
builder.Services.AddScoped<FleetQuery>();
builder.Services.AddScoped<OperationsQuery>();
builder.Services.AddScoped<MovementService>();
builder.Services.AddScoped<CostQuery>();
builder.Services.AddScoped<CostService>();
builder.Services.AddScoped<FreightService>();
builder.Services.AddScoped<InsightsQuery>();
builder.Services.AddScoped<FinanceQuery>();
builder.Services.AddScoped<TruckService>();
builder.Services.AddScoped<TripService>();
builder.Services.AddScoped<MaintenanceService>();
builder.Services.AddScoped<CargoService>();
builder.Services.AddScoped<DocumentService>();
builder.Services.AddScoped<DriverService>();
builder.Services.AddSingleton<FirstAccess>();

var app = builder.Build();

if (recovery)
{
    using var recoveryScope = app.Services.CreateScope();
    var services = recoveryScope.ServiceProvider;
    var users = services.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<YardUser>>();
    var user = args.Length == 2 ? await users.FindByNameAsync(args[1]) : null;
    if (user is { Role: Roles.Admin, Active: true } &&
        await services.GetRequiredService<AccountRecovery>().Issue(user, null) is string code)
        Console.WriteLine(code);
    else
    {
        Console.Error.WriteLine("Use recovery <usuário de administrador ativo>.");
        Environment.ExitCode = 1;
    }
    return;
}

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
    scope.ServiceProvider.GetRequiredService<FirstAccess>().Prepare(!db.Users.Any());
}

app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.XFrameOptions = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next();
});
app.UseHttpsRedirection();
var ui = Path.Combine(app.Environment.ContentRootPath, "Pages", "ui");
var assets = Path.Combine(ui, "assets");
if (Directory.Exists(assets))
{
    app.UseStaticFiles(new StaticFileOptions
    {
        RequestPath = "/ui/assets",
        FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(assets)
    });
}
app.UseWhen(context => context.Request.Path.StartsWithSegments("/api"), api =>
{
    api.UseMiddleware<MeasureApi>();
    ApiProblems.Configure(api);
    api.UseMiddleware<YardChanges>();
});
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    if (context.Request.Path.StartsWithSegments("/swagger") && !context.User.IsInRole(Roles.Admin))
    {
        context.Response.StatusCode = context.User.Identity?.IsAuthenticated == true ? 403 : 401;
        return;
    }
    await next();
});
app.UseSwagger();
app.UseSwaggerUI(options => options.UseRequestInterceptor(
    "function(request) { " +
    "if (request.method === 'GET') return request; " +
    "return fetch('/api/session').then(r => r.json()).then(session => { " +
    "request.headers['X-CSRF-TOKEN'] = session.token; return request; }); }"));

IResult Page() => Results.File(Path.Combine(ui, "index.html"), "text/html; charset=utf-8");
app.MapHealthChecks("/health").AllowAnonymous();
app.MapGet("/login.html", Page).AllowAnonymous();
app.MapGet("/", (HttpContext context) =>
    Results.Redirect(context.User.IsInRole(Roles.Manager) ? "/dashboard.html" : "/patio.html")).RequireAuthorization();
app.MapGet("/patio.html", Page).RequireAuthorization("Operate");
app.MapGet("/operacao.html", Page).RequireAuthorization();
app.MapGet("/dashboard.html", Page).RequireAuthorization();
app.MapGet("/motoristas.html", Page).RequireAuthorization();
app.MapGet("/manutencao.html", Page).RequireAuthorization();
app.MapGet("/analises.html", Page).RequireAuthorization();
app.MapGet("/financeiro.html", Page).RequireAuthorization();
app.MapGet("/custos.html", Page).RequireAuthorization();
app.MapGet("/relatorios.html", Page).RequireAuthorization();
app.MapGet("/auditoria.html", Page).RequireAuthorization("Admin");
app.MapGet("/admin.html", Page).RequireAuthorization("Admin");
app.MapGet("/api/admin/performance", (ApiMetrics metrics) => metrics.Snapshot()).RequireAuthorization("Admin");
app.MapHub<YardHub>("/live", options => options.CloseOnAuthenticationExpiration = true).RequireAuthorization();
app.MapControllers().RequireAuthorization();

app.Run();

public partial class Program { }
