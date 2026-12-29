using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QBWallet.Domain.Entities;
using QBWallet.Infrastructure.Persistence;
using QBWallet.WebApi.Security;

namespace QBWallet.WebApi.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize(Policy = "Admin")]
public abstract class AdminControllerBase(WalletDbContext db) : ControllerBase
{
    protected const int PageSize = 50;

    protected WalletDbContext Db { get; } = db;

    protected Guid AdminId => User.TryGetUserId(out var id) ? id : throw new InvalidOperationException("No user ID.");

    protected static bool ValidReason(string? reason) => reason?.Trim().Length is >= 5 and <= 500;

    protected BadRequestObjectResult ReasonRequired() => BadRequest(new { error = "Give a reason of 5 to 500 characters." });

    /// <summary>Added to the same save as the change, so neither can happen without the other.</summary>
    protected void Audit(string action, string targetType, object targetId, string details, string reason) =>
        Db.AdminAuditEntries.Add(new AdminAuditEntry
        {
            AdminId = AdminId,
            Action = action,
            TargetType = targetType,
            TargetId = targetId.ToString()!,
            Details = details.Length > 2000 ? details[..2000] : details,
            Reason = reason.Trim()
        });

    protected async Task<IActionResult> SaveAsync(CancellationToken cancellationToken, object? result = null)
    {
        try
        {
            await Db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return Conflict(new { error = "The record changed or conflicts with another one. Refresh and retry." });
        }
        return Ok(result ?? new { saved = true });
    }
}
