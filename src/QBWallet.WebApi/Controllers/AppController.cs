using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QBWallet.Infrastructure.Persistence;
using QBWallet.WebApi.Security;

namespace QBWallet.WebApi.Controllers;

[ApiController]
[Route("api")]
public sealed class AppController(WalletDbContext db) : ControllerBase
{
    [HttpGet("app-settings")]
    [AllowAnonymous]
    public async Task<IActionResult> Settings(CancellationToken cancellationToken)
    {
        var settings = await db.CurrentAppSettingsAsync(cancellationToken);
        return Ok(new PublicAppSettings(settings.AppName, settings.Theme, settings.AccentColor, settings.Announcement,
            settings.MarketplaceEnabled, settings.LotteryEnabled, settings.RegistrationOpen));
    }

    [HttpGet("me")]
    [Authorize(Policy = "MfaCompleted")]
    public async Task<IActionResult> Me() =>
        User.TryGetUserId(out var userId)
            ? Ok(new { id = userId, isAdmin = await db.IsAdminAsync(userId) })
            : Unauthorized();
}

public sealed record PublicAppSettings(string AppName, string Theme, string? AccentColor, string Announcement,
    bool MarketplaceEnabled, bool LotteryEnabled, bool RegistrationOpen);
