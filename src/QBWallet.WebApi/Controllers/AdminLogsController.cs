using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using QBWallet.Infrastructure.Persistence;
using QBWallet.WebApi.Logging;

namespace QBWallet.WebApi.Controllers;

public sealed class AdminLogsController(WalletDbContext db, SystemStatus status, ISettingsVault vault, AlertService alerts,
    LogQueue queue, LogSpool spool, ILogStore store) : AdminControllerBase(db)
{
    [HttpGet("logs")]
    public async Task<IActionResult> Entries([FromQuery] string? level, [FromQuery] string? search, [FromQuery] int skip = 0,
        CancellationToken cancellationToken = default)
    {
        if (skip is < 0 or > 1_000_000 || search?.Length > 100)
            return BadRequest(new { error = "Invalid search or page offset." });
        var query = Db.LogEntries.AsNoTracking();
        if (!string.IsNullOrEmpty(level))
        {
            if (!Enum.TryParse<LogLevel>(level, out var minimum))
                return BadRequest(new { error = "Unknown level." });
            query = query.Where(entry => entry.Level >= (int)minimum);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var text = search.Trim();
            query = Guid.TryParse(text, out var userId)
                ? query.Where(entry => entry.UserId == userId)
                : query.Where(entry => entry.Message.Contains(text) || entry.Category.Contains(text)
                    || entry.TraceId == text || entry.Path!.Contains(text));
        }
        var rows = await query.OrderByDescending(entry => entry.AtUtc).Skip(skip).Take(PageSize + 1).ToListAsync(cancellationToken);
        var items = rows.Take(PageSize).Select(entry => new LogRow(entry.Id, entry.AtUtc, ((LogLevel)entry.Level).ToString(),
            entry.Category, entry.Message, entry.Exception, entry.TraceId, entry.UserId, entry.Path, entry.Server));
        return Ok(new { items, hasMore = rows.Count > PageSize });
    }

    [HttpGet("logs/status")]
    public IActionResult Status()
    {
        var files = spool.Files();
        return Ok(new LogStatus(status.DatabaseAvailable, status.VaultAvailable, files.Count, files.Sum(file => file.Length),
            queue.Dropped, spool.DiscardedFiles, alerts.Recipients().Length, status.LastAlert));
    }

    [HttpGet("logs/settings")]
    public IActionResult Settings()
    {
        var stored = status.Stored;
        return Ok(new
        {
            settings = WithoutPassword(stored.Settings),
            hasPassword = stored.Settings.Smtp.Password.Length > 0,
            stored.Version,
            levels = LogSettings.Levels,
            securityModes = LogSettings.MailSecurity
        });
    }

    /// <summary>A null password keeps the saved one.</summary>
    [HttpPut("logs/settings")]
    public async Task<IActionResult> Update([FromBody] LogSettingsChange request, CancellationToken cancellationToken)
    {
        if (!ValidReason(request.Reason))
            return ReasonRequired();
        if (request.Settings is not { AlertRecipients: not null, Smtp: { Host: not null, From: not null, Username: not null } })
            return BadRequest(new { error = "Send complete settings." });

        var current = await vault.ReadAsync(cancellationToken);
        if (current.Version != request.Version)
            return ChangedElsewhere();
        var smtp = request.Settings.Smtp with
        {
            Host = request.Settings.Smtp.Host.Trim(),
            From = request.Settings.Smtp.From.Trim(),
            Password = request.Password ?? current.Settings.Smtp.Password
        };
        // Otherwise the saved password could be sent to a server the person saving does not know it for.
        var old = current.Settings.Smtp;
        if (request.Password is null && old.Password.Length > 0
            && (smtp.Host != old.Host || smtp.Port != old.Port || smtp.Username != old.Username || smtp.Security != old.Security))
            return BadRequest(new { error = "Enter the mail password again after changing the mail server or account." });
        var settings = request.Settings with
        {
            Smtp = smtp,
            AlertRecipients = request.Settings.AlertRecipients.Select(address => address?.Trim() ?? "").Where(address => address.Length > 0).ToArray()
        };
        if (settings.Validate() is { } problem)
            return BadRequest(new { error = problem });

        var version = await vault.WriteAsync(settings, current.Version, cancellationToken);
        if (version is null)
            return ChangedElsewhere();
        status.Stored = new StoredLogSettings(settings, version.Value);
        var passwordNote = settings.Smtp.Password == old.Password ? "" : "; mail password changed";
        Audit("update-log-settings", "Settings", "logging",
            $"{JsonSerializer.Serialize(WithoutPassword(current.Settings))} -> {JsonSerializer.Serialize(WithoutPassword(settings))}{passwordNote}",
            request.Reason!);
        return await SaveAsync(cancellationToken);
    }

    [HttpPost("logs/test-email")]
    [EnableRateLimiting("mfa")]
    public async Task<IActionResult> TestEmail(CancellationToken cancellationToken)
    {
        alerts.KnownAdministrators = await store.AdministratorEmailsAsync(cancellationToken);
        var result = await alerts.SendAsync("QBWallet: test alert",
            "This is a test of the alert email. No action is needed.", 1, cancellationToken);
        return Ok(new { result });
    }

    private ConflictObjectResult ChangedElsewhere() =>
        Conflict(new { error = "Another administrator changed these settings. Refresh and retry." });

    private static LogSettings WithoutPassword(LogSettings settings) =>
        settings with { Smtp = settings.Smtp with { Password = "" } };
}

public sealed record LogSettingsChange(LogSettings? Settings, string? Password, int Version, string? Reason);
public sealed record LogRow(Guid Id, DateTimeOffset AtUtc, string Level, string Category, string Message, string? Exception,
    string? TraceId, Guid? UserId, string? Path, string Server);
public sealed record LogStatus(bool DatabaseAvailable, bool VaultAvailable, int WaitingFiles, long WaitingBytes,
    long DroppedEntries, long DiscardedFiles, int AlertRecipients, string? LastAlert);
