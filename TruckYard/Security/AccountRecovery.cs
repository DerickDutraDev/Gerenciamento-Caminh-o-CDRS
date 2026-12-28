using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using TruckYard.Data;
using TruckYard.Models;

namespace TruckYard.Security;

public sealed class AccountRecovery(UserManager<YardUser> users, AppDbContext db, BrowserSessions sessions)
{
    public async Task<string?> Issue(YardUser user, ClaimsPrincipal? actor)
    {
        if (!user.Active) return null;
        await using var transaction = await db.Database.BeginTransactionAsync();
        db.AuditEvents.Add(new AuditEvent
        {
            ActorId = actor?.FindFirstValue(ClaimTypes.NameIdentifier) ?? "console",
            Actor = actor?.Identity?.Name ?? "Console local", OccurredAt = DateTime.UtcNow,
            Action = "Código de recuperação emitido", Account = user.UserName
        });
        if (!(await users.UpdateSecurityStampAsync(user)).Succeeded) return null;
        var code = await users.GeneratePasswordResetTokenAsync(user);
        await transaction.CommitAsync();
        sessions.EndAll(user.Id);
        return code;
    }

    public async Task<bool> Redeem(string username, string code, string newPassword)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();
        var user = await users.FindByNameAsync(username.Trim());
        if (user is not { Active: true }) return false;
        user.LockoutEnd = null;
        user.AccessFailedCount = 0;
        var result = await users.ResetPasswordAsync(user, code.Trim(), newPassword);
        if (!result.Succeeded) return false;
        await transaction.CommitAsync();
        sessions.EndAll(user.Id);
        return true;
    }
}
