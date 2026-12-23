using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TruckYard.Data;
using TruckYard.Security;

namespace TruckYard.Controllers;

[ApiController]
[Authorize(Policy = "Admin")]
[Route("api/admin")]
public class AdminController(AppDbContext db, UserManager<YardUser> users) : ControllerBase
{
    public record NewUser(string Username, string Password, string Role);
    public record Access(string Role, bool Active);
    public record PasswordReset(string Password);
    public record Settings(string Name);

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
        return NoContent();
    }

    [HttpPost("users/{id}/password")]
    public async Task<IActionResult> ResetPassword(string id, PasswordReset request)
    {
        if (users.GetUserId(User) == id) return Conflict("Use a opção de alterar sua senha.");
        var user = await users.FindByIdAsync(id);
        if (user == null) return NotFound();
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var result = await users.ResetPasswordAsync(user, token, request.Password);
        return result.Succeeded ? NoContent() : BadRequest(AccountSecurity.Describe(result));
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
