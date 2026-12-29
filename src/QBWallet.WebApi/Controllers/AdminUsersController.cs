using System.Net.Mail;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QBWallet.Domain.Entities;
using QBWallet.Infrastructure.Identity;
using QBWallet.Infrastructure.Persistence;
using QBWallet.WebApi.Security;

namespace QBWallet.WebApi.Controllers;

/// <summary>Account support. Wallet seeds, keys and authenticator secrets are never returned.</summary>
public sealed partial class AdminUsersController(WalletDbContext db, ILookupNormalizer normalizer) : AdminControllerBase(db)
{
    private const long MaxCreditAdjustment = 1_000_000_000;

    [GeneratedRegex(@"^[A-Za-z0-9._@+-]{3,64}$")]
    private static partial Regex UserNamePattern();

    [HttpGet("users")]
    public async Task<IActionResult> Search([FromQuery] string? search, [FromQuery] int skip = 0, CancellationToken cancellationToken = default)
    {
        if (skip is < 0 or > 1_000_000 || search?.Length > 256)
            return BadRequest(new { error = "Invalid search." });
        IQueryable<ApplicationUser> query = Db.Users.AsNoTracking();
        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            var normalized = normalizer.NormalizeName(term);
            query = Guid.TryParse(term, out var id)
                ? query.Where(user => user.Id == id)
                : query.Where(user => user.NormalizedEmail!.Contains(normalized) || user.NormalizedUserName!.Contains(normalized));
        }
        var users = await query.OrderBy(user => user.NormalizedUserName).Skip(skip).Take(PageSize + 1)
            .Select(user => new AdminUserRow(user.Id, user.UserName, user.Email, user.IsSuspended, user.TwoFactorEnabled,
                Db.UserRoles.Any(role => role.UserId == user.Id && role.RoleId == WalletDbContext.AdminRoleId)))
            .ToListAsync(cancellationToken);
        return Ok(new { items = users.Take(PageSize), hasMore = users.Count > PageSize });
    }

    [HttpGet("users/{id:guid}")]
    public async Task<IActionResult> Detail(Guid id, CancellationToken cancellationToken)
    {
        var user = await Db.Users.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (user is null)
            return NotFound();
        var account = await Db.PracticeAccounts.AsNoTracking().SingleOrDefaultAsync(item => item.UserId == id, cancellationToken);
        var startingCredits = await Db.LotterySettings.Where(item => item.Id == LotterySettings.SingletonId)
            .Select(item => (long?)item.StartingCredits).SingleOrDefaultAsync(cancellationToken)
            ?? new LotterySettings().StartingCredits;
        return Ok(new AdminUserDetail(
            user.Id,
            user.UserName,
            user.Email,
            user.PhoneNumber,
            user.IsSuspended,
            user.TwoFactorEnabled,
            user.LockoutEnd > DateTimeOffset.UtcNow ? user.LockoutEnd : null,
            user.AccessFailedCount,
            await Db.UserRoles.AnyAsync(role => role.UserId == id && role.RoleId == WalletDbContext.AdminRoleId, cancellationToken),
            await Db.UserLogins.Where(login => login.UserId == id).Select(login => login.LoginProvider).ToListAsync(cancellationToken),
            account?.Balance ?? startingCredits,
            await Db.CryptoWallets.AsNoTracking().Where(wallet => wallet.UserId == id)
                .Select(wallet => new AdminWalletRow(wallet.Network, wallet.PublicAddress, wallet.CreatedAtUtc))
                .ToListAsync(cancellationToken),
            await Db.MarketplaceStores.Where(store => store.OwnerId == id).Select(store => store.Name).SingleOrDefaultAsync(cancellationToken),
            await Db.MarketplaceOrders.CountAsync(order => order.BuyerId == id, cancellationToken),
            await Db.MarketplaceOrders.CountAsync(order => order.SellerId == id, cancellationToken),
            await Db.LotteryTickets.CountAsync(ticket => ticket.BuyerId == id, cancellationToken)));
    }

    [HttpPut("users/{id:guid}/profile")]
    public async Task<IActionResult> UpdateProfile(Guid id, [FromBody] ProfileCorrection request, CancellationToken cancellationToken)
    {
        if (!ValidReason(request.Reason))
            return ReasonRequired();
        var userName = request.UserName?.Trim() ?? string.Empty;
        var email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        var phone = string.IsNullOrWhiteSpace(request.PhoneNumber) ? null : request.PhoneNumber.Trim();
        if (!UserNamePattern().IsMatch(userName))
            return BadRequest(new { error = "Usernames are 3 to 64 letters, digits or . _ @ + -" });
        if (email is not null && (email.Length > 256 || !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email))
            return BadRequest(new { error = "Enter a valid email address." });
        if (phone?.Length > 32)
            return BadRequest(new { error = "The phone number is too long." });

        var user = await Db.Users.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (user is null)
            return NotFound();
        var normalizedName = normalizer.NormalizeName(userName);
        var normalizedEmail = email is null ? null : normalizer.NormalizeEmail(email);
        if (await Db.Users.AnyAsync(item => item.Id != id && (item.NormalizedUserName == normalizedName
                || (normalizedEmail != null && item.NormalizedEmail == normalizedEmail)), cancellationToken))
            return Conflict(new { error = "Another account already uses that username or email." });

        var details = $"username: {user.UserName} -> {userName}; email: {user.Email} -> {email}; phone: {user.PhoneNumber} -> {phone}";
        if (user.Email != email)
            user.EmailConfirmed = false;
        user.UserName = userName;
        user.NormalizedUserName = normalizedName;
        user.Email = email;
        user.NormalizedEmail = normalizedEmail;
        user.PhoneNumber = phone;
        user.ConcurrencyStamp = Guid.NewGuid().ToString();
        Audit("update-profile", "User", id, details, request.Reason!);
        return await SaveAsync(cancellationToken);
    }

    [HttpPost("users/{id:guid}/actions")]
    public async Task<IActionResult> Act(Guid id, [FromBody] UserAction request, CancellationToken cancellationToken)
    {
        if (!ValidReason(request.Reason))
            return ReasonRequired();
        var user = await Db.Users.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (user is null)
            return NotFound();
        // Keeps the acting administrator from locking everyone out by mistake.
        if (id == AdminId && request.Action is "suspend" or "revoke-admin" or "reset-mfa")
            return Conflict(new { error = "Ask another administrator to do this to your account." });

        var role = await Db.UserRoles.SingleOrDefaultAsync(
            item => item.UserId == id && item.RoleId == WalletDbContext.AdminRoleId, cancellationToken);
        switch (request.Action)
        {
            case "suspend":
                user.IsSuspended = true;
                break;
            case "restore":
                user.IsSuspended = false;
                break;
            case "unlock":
                user.LockoutEnd = null;
                user.AccessFailedCount = 0;
                break;
            case "reset-mfa":
                user.TwoFactorEnabled = false;
                user.LockoutEnd = null;
                user.AccessFailedCount = 0;
                user.SecurityStamp = Guid.NewGuid().ToString("N");
                // Authenticator key and recovery codes; the user enrolls again at next sign-in.
                Db.UserTokens.RemoveRange(await Db.UserTokens
                    .Where(token => token.UserId == id && token.LoginProvider == "[AspNetUserStore]")
                    .ToListAsync(cancellationToken));
                break;
            case "grant-admin":
                if (role is null)
                    Db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = id, RoleId = WalletDbContext.AdminRoleId });
                break;
            case "revoke-admin":
                if (role is not null)
                    Db.UserRoles.Remove(role);
                break;
            default:
                return BadRequest(new { error = "Unknown action." });
        }
        user.ConcurrencyStamp = Guid.NewGuid().ToString();
        Audit(request.Action, "User", id, string.Empty, request.Reason!);
        return await SaveAsync(cancellationToken);
    }

    [HttpPost("users/{id:guid}/credits")]
    public async Task<IActionResult> AdjustCredits(Guid id, [FromBody] CreditAdjustment request, CancellationToken cancellationToken)
    {
        if (!ValidReason(request.Reason))
            return ReasonRequired();
        if (request.Delta == 0 || request.Delta is < -MaxCreditAdjustment or > MaxCreditAdjustment)
            return BadRequest(new { error = "Enter a non-zero adjustment of at most 1,000,000,000 credits." });
        if (id == AdminId)
            return Conflict(new { error = "Ask another administrator to adjust your own credits." });
        if (!await Db.Users.AnyAsync(user => user.Id == id, cancellationToken))
            return NotFound();

        var account = await Db.PracticeAccounts.SingleOrDefaultAsync(item => item.UserId == id, cancellationToken);
        if (account is null)
        {
            var settings = await Db.LotterySettings.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == LotterySettings.SingletonId, cancellationToken) ?? new LotterySettings();
            account = new PracticeAccount { UserId = id, Balance = settings.StartingCredits };
            Db.PracticeAccounts.Add(account);
        }
        var before = account.Balance;
        if (before + request.Delta < 0)
            return Conflict(new { error = $"The balance is {before}; it cannot go below zero." });
        account.Balance = before + request.Delta;
        account.Revision = Guid.NewGuid();
        Audit("adjust-credits", "User", id, $"balance: {before} -> {account.Balance}", request.Reason!);
        return await SaveAsync(cancellationToken, new { balance = account.Balance });
    }
}

public sealed record AdminUserRow(Guid Id, string? UserName, string? Email, bool IsSuspended, bool MfaEnabled, bool IsAdmin);
public sealed record AdminWalletRow(string Network, string PublicAddress, DateTimeOffset CreatedAtUtc);
public sealed record AdminUserDetail(Guid Id, string? UserName, string? Email, string? PhoneNumber, bool IsSuspended, bool MfaEnabled,
    DateTimeOffset? LockedUntilUtc, int FailedAttempts, bool IsAdmin, IReadOnlyList<string> SignInProviders, long PracticeCredits,
    IReadOnlyList<AdminWalletRow> Wallets, string? StoreName, int Purchases, int Sales, int LotteryTickets);
public sealed record ProfileCorrection(string? UserName, string? Email, string? PhoneNumber, string? Reason);
public sealed record UserAction(string Action, string? Reason);
public sealed record CreditAdjustment(long Delta, string? Reason);
