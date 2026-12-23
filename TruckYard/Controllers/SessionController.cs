using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Security;

namespace TruckYard.Controllers;

[ApiController]
[Route("api/session")]
public class SessionController(AppDbContext db, UserManager<YardUser> users, SignInManager<YardUser> signIn,
    FirstAccess firstAccess, IAntiforgery antiforgery) : ControllerBase
{
    public record Credentials(string Username, string Password);
    public record Setup(string Code, string Username, string Password);
    public record PasswordChange(string CurrentPassword, string NewPassword);

    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> Current()
    {
        var authenticated = User.Identity?.IsAuthenticated == true;
        return Ok(new
        {
            token = antiforgery.GetAndStoreTokens(HttpContext).RequestToken,
            setup = !authenticated && !await db.Users.AnyAsync(),
            username = User.Identity?.Name,
            role = User.FindFirstValue(ClaimTypes.Role),
            yard = authenticated ? await db.Settings.Select(s => s.Name).SingleAsync() : null
        });
    }

    [AllowAnonymous]
    [HttpPost("setup")]
    public async Task<IActionResult> CreateAdmin(Setup request)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (await db.Users.AnyAsync()) return Conflict("O administrador inicial já foi criado.");
        if (!firstAccess.Accepts(request.Code)) return BadRequest("Código de primeiro acesso inválido.");

        var admin = new YardUser { UserName = request.Username.Trim(), Role = Roles.Admin };
        var result = await users.CreateAsync(admin, request.Password);
        if (!result.Succeeded) return BadRequest(AccountSecurity.Describe(result));

        await transaction.CommitAsync();
        firstAccess.Clear();
        await signIn.SignInAsync(admin, isPersistent: false);
        return NoContent();
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login(Credentials request)
    {
        var user = await users.FindByNameAsync(request.Username.Trim());
        if (user is { Active: true })
        {
            var result = await signIn.PasswordSignInAsync(user, request.Password, isPersistent: false, lockoutOnFailure: true);
            if (result.Succeeded) return NoContent();
        }
        return Unauthorized("Verifique usuário e senha ou tente novamente mais tarde.");
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return NoContent();
    }

    [HttpPost("password")]
    public async Task<IActionResult> ChangePassword(PasswordChange request)
    {
        var user = await users.GetUserAsync(User);
        if (user == null) return Unauthorized();
        var result = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded) return BadRequest(AccountSecurity.Describe(result));
        await signIn.RefreshSignInAsync(user);
        return NoContent();
    }
}
