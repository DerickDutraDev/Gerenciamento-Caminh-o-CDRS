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

var builder = WebApplication.CreateBuilder(args);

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
builder.Services.AddSwaggerGen();
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services.AddDataProtection()
    .SetApplicationName("TruckYard")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, "data", "keys")));
builder.Services.AddHttpContextAccessor();
builder.Services.AddYardSecurity();
builder.Services.AddScoped<TruckService>();
builder.Services.AddScoped<TripService>();
builder.Services.AddScoped<MaintenanceService>();
builder.Services.AddScoped<CargoService>();
builder.Services.AddScoped<DocumentService>();
builder.Services.AddScoped<DriverService>();
builder.Services.AddSingleton<FirstAccess>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.Migrate();
    scope.ServiceProvider.GetRequiredService<FirstAccess>().Prepare(!db.Users.Any());
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseWhen(context => context.Request.Path.StartsWithSegments("/api"), ApiProblems.Configure);
app.UseAuthentication();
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

IResult Page(string file) => Results.File(Path.Combine(app.Environment.ContentRootPath, "Pages", file), "text/html; charset=utf-8");
app.MapGet("/", (HttpContext context) =>
    Results.Redirect(context.User.IsInRole(Roles.Manager) ? "/dashboard.html" : "/patio.html")).RequireAuthorization();
app.MapGet("/patio.html", () => Page("patio.html")).RequireAuthorization("Operate");
app.MapGet("/dashboard.html", () => Page("dashboard.html")).RequireAuthorization();
app.MapGet("/motoristas.html", () => Page("gestao.html")).RequireAuthorization();
app.MapGet("/manutencao.html", () => Page("gestao.html")).RequireAuthorization();
app.MapGet("/relatorios.html", () => Page("relatorios.html")).RequireAuthorization();
app.MapGet("/auditoria.html", () => Page("auditoria.html")).RequireAuthorization("Admin");
app.MapGet("/admin.html", () => Page("admin.html")).RequireAuthorization("Admin");
app.MapControllers().RequireAuthorization();

app.Run();

public partial class Program { }
