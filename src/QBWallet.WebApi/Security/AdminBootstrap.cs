using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using QBWallet.Domain.Entities;
using QBWallet.Infrastructure.Persistence;

namespace QBWallet.WebApi.Security;

/// <summary>
/// Server-side command that grants the administrator role. It is the only way to create the first
/// administrator, so it requires access to the server and database.
/// </summary>
public static class AdminBootstrap
{
    public static async Task<int> GrantAsync(string connectionString, string emailOrUserId)
    {
        var options = new DbContextOptionsBuilder<WalletDbContext>().UseSqlServer(connectionString).Options;
        await using var db = new WalletDbContext(options);
        return await GrantAsync(db, emailOrUserId, Console.Out);
    }

    public static async Task<int> GrantAsync(WalletDbContext db, string emailOrUserId, TextWriter output)
    {
        var normalized = new UpperInvariantLookupNormalizer().NormalizeEmail(emailOrUserId);
        var user = Guid.TryParse(emailOrUserId, out var id)
            ? await db.Users.SingleOrDefaultAsync(item => item.Id == id)
            : await db.Users.SingleOrDefaultAsync(item => item.NormalizedEmail == normalized);
        if (user is null)
        {
            await output.WriteLineAsync("No account found. Sign in to the app once, then run this again with that account's email or user ID.");
            return 1;
        }
        if (await db.UserRoles.AnyAsync(item => item.UserId == user.Id && item.RoleId == WalletDbContext.AdminRoleId))
        {
            await output.WriteLineAsync($"{user.Email ?? user.UserName} is already an administrator.");
            return 0;
        }
        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = WalletDbContext.AdminRoleId });
        db.AdminAuditEntries.Add(new AdminAuditEntry
        {
            Action = "grant-admin",
            TargetType = "User",
            TargetId = user.Id.ToString(),
            Reason = "Granted with the server command line."
        });
        await db.SaveChangesAsync();
        await output.WriteLineAsync($"{user.Email ?? user.UserName} is now an administrator.");
        return 0;
    }
}
