using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QBWallet.Domain.Entities;
using QBWallet.Infrastructure.Persistence;

namespace QBWallet.WebApi.Controllers;

public sealed partial class AdminSettingsController(WalletDbContext db) : AdminControllerBase(db)
{
    private const long MaxFlatFee = 1_000_000;

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex ColorPattern();

    [HttpGet("overview")]
    public async Task<IActionResult> Overview(CancellationToken cancellationToken)
    {
        var active = Db.MarketplaceOrders.Where(order => order.Status != MarketplaceOrderStatus.Cancelled);
        return Ok(new AdminOverview(
            await Db.Users.CountAsync(cancellationToken),
            await Db.Users.CountAsync(user => user.IsSuspended, cancellationToken),
            await Db.CryptoWallets.CountAsync(cancellationToken),
            await Db.MarketplaceStores.CountAsync(cancellationToken),
            await active.CountAsync(cancellationToken),
            await active.SumAsync(order => order.SubtotalCents, cancellationToken),
            await active.SumAsync(order => order.PlatformFeeCents, cancellationToken),
            await Db.Lotteries.CountAsync(lottery => lottery.Status == LotteryStatus.Open, cancellationToken),
            await Db.LotteryTickets.SumAsync(ticket => ticket.Commission, cancellationToken)));
    }

    [HttpGet("settings")]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        var app = await Db.AppSettings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == AppSettings.SingletonId, cancellationToken) ?? new AppSettings();
        var lottery = await Db.LotterySettings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == LotterySettings.SingletonId, cancellationToken) ?? new LotterySettings();
        var commissions = await Db.CommissionRates.AsNoTracking().OrderBy(rate => rate.Feature).ToListAsync(cancellationToken);
        return Ok(new { app, themes = AppSettings.Themes, commissions, lottery });
    }

    [HttpPut("settings/app")]
    public async Task<IActionResult> UpdateApp([FromBody] AppSettingsChange request, CancellationToken cancellationToken)
    {
        if (!ValidReason(request.Reason))
            return ReasonRequired();
        var name = request.AppName?.Trim() ?? string.Empty;
        var announcement = request.Announcement?.Trim() ?? string.Empty;
        var accent = string.IsNullOrWhiteSpace(request.AccentColor) ? null : request.AccentColor.Trim().ToLowerInvariant();
        if (name.Length is 0 or > 40 || announcement.Length > 500)
            return BadRequest(new { error = "The name is 1 to 40 characters and the announcement at most 500." });
        if (!AppSettings.Themes.Contains(request.Theme) || (accent is not null && !ColorPattern().IsMatch(accent)))
            return BadRequest(new { error = "Choose a listed theme and a colour such as #65e1b5." });

        var settings = await Db.AppSettings.SingleOrDefaultAsync(item => item.Id == AppSettings.SingletonId, cancellationToken);
        if (settings is null)
        {
            settings = new AppSettings();
            Db.AppSettings.Add(settings);
        }
        if (settings.Revision != request.Revision)
            return Conflict(new { error = "Another administrator changed these settings. Refresh and retry." });

        var before = Describe(settings);
        settings.AppName = name;
        settings.Theme = request.Theme!;
        settings.AccentColor = accent;
        settings.Announcement = announcement;
        settings.MarketplaceEnabled = request.MarketplaceEnabled;
        settings.LotteryEnabled = request.LotteryEnabled;
        settings.RegistrationOpen = request.RegistrationOpen;
        settings.Revision = Guid.NewGuid();
        Audit("update-app-settings", "Settings", "app", $"{before} -> {Describe(settings)}", request.Reason!);
        return await SaveAsync(cancellationToken, settings);
    }

    [HttpPut("settings/commissions/{feature}")]
    public async Task<IActionResult> UpdateCommission(string feature, [FromBody] CommissionChange request, CancellationToken cancellationToken)
    {
        if (!ValidReason(request.Reason))
            return ReasonRequired();
        if (request.RateBasisPoints is < 0 or > 10_000 || request.FlatFee is < 0 or > MaxFlatFee)
            return BadRequest(new { error = "Use a percentage from 0 to 100 and a flat amount from 0 to 1,000,000." });
        var rate = await Db.CommissionRates.SingleOrDefaultAsync(item => item.Feature == feature, cancellationToken);
        if (rate is null)
            return NotFound();
        var details = $"basis points {rate.RateBasisPoints} -> {request.RateBasisPoints}; flat {rate.FlatFee} -> {request.FlatFee}";
        rate.RateBasisPoints = request.RateBasisPoints;
        rate.FlatFee = request.FlatFee;
        Audit("update-commission", "Commission", rate.Feature, details, request.Reason!);
        return await SaveAsync(cancellationToken);
    }

    [HttpPut("settings/lottery")]
    public async Task<IActionResult> UpdateLottery([FromBody] LotterySettingsChange request, CancellationToken cancellationToken)
    {
        if (!ValidReason(request.Reason))
            return ReasonRequired();
        if (request.MaxPool is < 2 or > 1_000_000_000 || request.StartingCredits is < 0 or > 1_000_000_000 || request.ExpiryDays is < 1 or > 3650)
            return BadRequest(new { error = "Maximum pool is 2 to 1,000,000,000, starting credits 0 or more, and expiry 1 to 3650 days." });
        var settings = await Db.LotterySettings.SingleOrDefaultAsync(item => item.Id == LotterySettings.SingletonId, cancellationToken);
        if (settings is null)
        {
            settings = new LotterySettings();
            Db.LotterySettings.Add(settings);
        }
        var details = $"max pool {settings.MaxPool} -> {request.MaxPool}; starting credits {settings.StartingCredits} -> {request.StartingCredits}; "
            + $"expiry days {settings.ExpiryDays} -> {request.ExpiryDays}";
        settings.MaxPool = request.MaxPool;
        settings.StartingCredits = request.StartingCredits;
        settings.ExpiryDays = request.ExpiryDays;
        Audit("update-lottery-settings", "Settings", "lottery", details, request.Reason!);
        return await SaveAsync(cancellationToken);
    }

    [HttpGet("audit")]
    public async Task<IActionResult> AuditLog([FromQuery] int skip = 0, CancellationToken cancellationToken = default)
    {
        if (skip is < 0 or > 1_000_000)
            return BadRequest(new { error = "Invalid page offset." });
        var entries = await Db.AdminAuditEntries.AsNoTracking().OrderByDescending(entry => entry.Id)
            .Skip(skip).Take(PageSize + 1)
            .Select(entry => new AuditRow(entry.Id, entry.AtUtc,
                Db.Users.Where(user => user.Id == entry.AdminId).Select(user => user.Email ?? user.UserName).FirstOrDefault() ?? "Server command line",
                entry.Action, entry.TargetType, entry.TargetId, entry.Details, entry.Reason))
            .ToListAsync(cancellationToken);
        return Ok(new { items = entries.Take(PageSize), hasMore = entries.Count > PageSize });
    }

    private static string Describe(AppSettings s) =>
        $"name={s.AppName}, theme={s.Theme}, accent={s.AccentColor}, marketplace={s.MarketplaceEnabled}, lottery={s.LotteryEnabled}, "
        + $"registration={s.RegistrationOpen}, announcement={s.Announcement}";
}

public sealed record AdminOverview(int Users, int SuspendedUsers, int Wallets, int Stores, int Orders, long SalesCents,
    long SalesCommissionCents, int OpenLotteries, long LotteryCommissionCredits);
public sealed record AppSettingsChange(string? AppName, string? Theme, string? AccentColor, string? Announcement,
    bool MarketplaceEnabled, bool LotteryEnabled, bool RegistrationOpen, Guid Revision, string? Reason);
public sealed record CommissionChange(int RateBasisPoints, long FlatFee, string? Reason);
public sealed record LotterySettingsChange(long MaxPool, long StartingCredits, int ExpiryDays, string? Reason);
public sealed record AuditRow(long Id, DateTimeOffset AtUtc, string Admin, string Action, string TargetType, string TargetId, string Details, string Reason);
