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
    FirstAccess firstAccess, IAntiforgery antiforgery, BrowserSessions sessions, AccountRecovery recovery) : ControllerBase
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

    public record RecoveryRequest(string Username, string Code, string NewPassword);

    [AllowAnonymous]
    [HttpPost("recover")]
    public async Task<IActionResult> Recover(RecoveryRequest request)
    {
        if (User.Identity?.IsAuthenticated == true) return Conflict("Saia da conta antes de usar o código.");
        if (request.Code.Length > 2048 || request.Username.Length > 256 ||
            !await recovery.Redeem(request.Username, request.Code, request.NewPassword))
            return BadRequest("Confira o usuário, o código de recuperação e os requisitos da senha.");
        return NoContent();
    }

    [HttpGet("devices")]
    public IActionResult Devices() => Ok(sessions.List(users.GetUserId(User)!, BrowserSessions.Current(User)));

    [HttpDelete("devices/{id:guid}")]
    public IActionResult Revoke(Guid id)
    {
        if (BrowserSessions.Current(User) == id) return Conflict("Use Sair para encerrar a sessão atual.");
        sessions.End(users.GetUserId(User)!, id);
        return NoContent();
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
        if (request.CurrentPassword == request.NewPassword) return BadRequest("Escolha uma senha diferente da atual.");
        var result = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded) return BadRequest(AccountSecurity.Describe(result));
        sessions.EndAll(user.Id);
        await signIn.SignInAsync(user, isPersistent: false);
        return NoContent();
    }
}
