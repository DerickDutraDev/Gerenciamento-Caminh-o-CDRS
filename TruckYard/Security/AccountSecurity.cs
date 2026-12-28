using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using TruckYard.Data;

namespace TruckYard.Security;

public sealed class YardPrincipalFactory(UserManager<YardUser> users, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<YardUser>(users, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(YardUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(ClaimTypes.Role, user.Role));
        return identity;
    }
}

public static class AccountSecurity
{
    public static string Describe(IdentityResult result) => result.Errors.First().Code switch
    {
        "DuplicateUserName" => "Este nome de usuário já está em uso.",
        "InvalidUserName" => "Use um usuário sem espaços ou acentos.",
        "PasswordMismatch" => "Senha atual incorreta.",
        "ConcurrencyFailure" => "A conta foi alterada. Atualize a página e tente novamente.",
        var code when code.StartsWith("Password", StringComparison.Ordinal) => "Use pelo menos 12 caracteres com maiúsculas, minúsculas e números.",
        _ => "Não foi possível salvar a conta. Atualize a página e tente novamente."
    };

    public static void AddYardSecurity(this IServiceCollection services)
    {
        services.AddSingleton<BrowserSessions>();
        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromMinutes(15));
        services.AddIdentityCore<YardUser>(options =>
        {
            options.Password.RequiredLength = 12;
            options.Password.RequireNonAlphanumeric = false;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        })
        .AddEntityFrameworkStores<AppDbContext>()
        .AddSignInManager()
        .AddClaimsPrincipalFactory<YardPrincipalFactory>()
        .AddDefaultTokenProviders();

        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = "TruckYard.Session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.LoginPath = "/login.html";
            options.AccessDeniedPath = "/dashboard.html";
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = false;
            options.Events.OnSigningIn = context =>
            {
                context.HttpContext.RequestServices.GetRequiredService<BrowserSessions>().Start(context);
                return Task.CompletedTask;
            };
            options.Events.OnSigningOut = context =>
            {
                var principal = context.HttpContext.User;
                if (principal.FindFirstValue(ClaimTypes.NameIdentifier) is string userId)
                    context.HttpContext.RequestServices.GetRequiredService<BrowserSessions>()
                        .End(userId, BrowserSessions.Current(principal));
                return Task.CompletedTask;
            };
            options.Events.OnValidatePrincipal = async context =>
            {
                var manager = context.HttpContext.RequestServices.GetRequiredService<SignInManager<YardUser>>();
                var user = await manager.ValidateSecurityStampAsync(context.Principal);
                var sessions = context.HttpContext.RequestServices.GetRequiredService<BrowserSessions>();
                if (user is not { Active: true } || !context.Principal!.IsInRole(user.Role) || !sessions.Active(context.Principal))
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                }
            };
        });

        services.AddAntiforgery(options => options.HeaderName = "X-CSRF-TOKEN");
        services.AddAuthorizationBuilder()
            .AddPolicy("Operate", policy => policy.RequireRole(Roles.Admin, Roles.Operator))
            .AddPolicy("Admin", policy => policy.RequireRole(Roles.Admin));
    }
}
