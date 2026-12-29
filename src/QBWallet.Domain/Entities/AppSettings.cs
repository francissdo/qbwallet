namespace QBWallet.Domain.Entities;

/// <summary>Single-row runtime settings that administrators edit in the admin module.</summary>
public sealed class AppSettings
{
    public const int SingletonId = 1;
    public static readonly string[] Themes = ["midnight", "ocean", "violet", "light"];

    public int Id { get; set; } = SingletonId;
    public string AppName { get; set; } = "QBWallet";
    public string Theme { get; set; } = "midnight";
    public string? AccentColor { get; set; }
    public string Announcement { get; set; } = string.Empty;
    public bool MarketplaceEnabled { get; set; } = true;
    public bool LotteryEnabled { get; set; } = true;
    public bool RegistrationOpen { get; set; } = true;
    public Guid Revision { get; set; }
}
