using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using QBWallet.Domain.Entities;
using QBWallet.Infrastructure.Persistence;

namespace QBWallet.WebApi.Security;

public sealed class AdminRequirement : IAuthorizationRequirement;

/// <summary>Checks the role in the database so that revoking it takes effect immediately.</summary>
public sealed class AdminRequirementHandler(WalletDbContext db) : AuthorizationHandler<AdminRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, AdminRequirement requirement)
    {
        if (context.User.TryGetUserId(out var userId) && await db.IsAdminAsync(userId))
            context.Succeed(requirement);
    }
}

public static class UserExtensions
{
    public static bool TryGetUserId(this ClaimsPrincipal user, out Guid userId) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub"), out userId);

    public static Task<bool> IsAdminAsync(this WalletDbContext db, Guid userId) =>
        db.UserRoles.AnyAsync(userRole => userRole.UserId == userId
            && db.Roles.Any(role => role.Id == userRole.RoleId && role.Name == AdminAuditEntry.AdminRole)
            && db.Users.Any(user => user.Id == userId && !user.IsSuspended));

    public static async Task<AppSettings> CurrentAppSettingsAsync(this WalletDbContext db, CancellationToken cancellationToken) =>
        await db.AppSettings.AsNoTracking().SingleOrDefaultAsync(item => item.Id == AppSettings.SingletonId, cancellationToken)
            ?? new AppSettings();
}
