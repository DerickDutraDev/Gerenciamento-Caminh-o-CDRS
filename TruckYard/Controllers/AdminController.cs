using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using TruckYard.Services;
using TruckYard.Data;
using TruckYard.Security;

namespace TruckYard.Controllers;

[ApiController]
[Authorize(Policy = "Admin")]
[Route("api/admin")]
public class AdminController(AppDbContext db, UserManager<YardUser> users,
    SignInManager<YardUser> signIn, BrowserSessions sessions, AccountRecovery recovery) : ControllerBase
{
    public record NewUser(string Username, string Password, string Role);
    public record Access(string Role, bool Active);
    public record Confirmation(string CurrentPassword);
    public record Settings(string Name);

    [HttpGet("status")]
    public async Task<IActionResult> Status([FromServices] HealthCheckService checks,
        [FromServices] IEnumerable<BackupStore> stores, CancellationToken token)
    {
        var report = await checks.CheckHealthAsync(token);
        return Ok(new
        {
            Database = report.Entries["database"].Status.ToString(),
            Backup = stores.SingleOrDefault()?.State ?? new BackupState("disabled", null)
        });
    }

    [HttpGet("users")]
    public async Task<IActionResult> List() =>
        Ok(await db.Users.OrderBy(u => u.UserName)
            .Select(u => new { u.Id, u.UserName, u.Role, u.Active })
            .ToListAsync());

    [HttpPost("users")]
    public async Task<IActionResult> Create(NewUser request)
    {
        if (!Roles.IsValid(request.Role)) return BadRequest("Perfil inválido.");
        await using var transaction = await db.Database.BeginTransactionAsync();
        var user = new YardUser { UserName = request.Username.Trim(), Role = request.Role };
        var result = await users.CreateAsync(user, request.Password);
        if (!result.Succeeded) return BadRequest(AccountSecurity.Describe(result));
        await transaction.CommitAsync();
        return Ok(new { user.Id });
    }

    [HttpPut("users/{id}")]
    public async Task<IActionResult> Update(string id, Access request)
    {
        if (!Roles.IsValid(request.Role)) return BadRequest("Perfil inválido.");
        if (users.GetUserId(User) == id) return Conflict("Você não pode alterar seu próprio acesso.");

        await using var transaction = await db.Database.BeginTransactionAsync();
        var user = await users.FindByIdAsync(id);
        if (user == null) return NotFound();
        if (user.Role == Roles.Admin && (!request.Active || request.Role != Roles.Admin)
            && !await db.Users.AnyAsync(u => u.Id != id && u.Active && u.Role == Roles.Admin))
            return Conflict("Mantenha pelo menos um administrador ativo.");

        user.Role = request.Role;
        user.Active = request.Active;
        var result = await users.UpdateSecurityStampAsync(user);
        if (!result.Succeeded) return Conflict(AccountSecurity.Describe(result));
        await transaction.CommitAsync();
        sessions.EndAll(user.Id);
        return NoContent();
    }

    [HttpPost("users/{id}/recovery")]
    public async Task<IActionResult> IssueRecovery(string id, Confirmation request)
    {
        var actor = await users.GetUserAsync(User);
        if (actor == null || !(await signIn.CheckPasswordSignInAsync(actor, request.CurrentPassword, true)).Succeeded)
            return BadRequest("Confira sua senha ou tente novamente mais tarde.");
        if (actor.Id == id) return Conflict("Use a opção de alterar sua senha.");
        var user = await users.FindByIdAsync(id);
        if (user == null) return NotFound();
        var code = await recovery.Issue(user, User);
        return code == null ? Conflict("Confira se a conta está ativa e tente novamente.") : Ok(new { code });
    }

    [HttpPut("settings")]
    public async Task<IActionResult> Save(Settings request)
    {
        var name = request.Name.Trim();
        if (name.Length is < 1 or > 80) return BadRequest("Informe o nome da unidade com até 80 caracteres.");
        var settings = await db.Settings.SingleAsync();
        settings.Name = name;
        await db.SaveChangesAsync();
        return NoContent();
    }
}
