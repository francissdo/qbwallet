namespace QBWallet.WebApi.Logging;

/// <summary>What the monitors last saw, plus the cached copy of the settings in Vault.</summary>
public sealed class SystemStatus
{
    private volatile StoredLogSettings _stored = new(new LogSettings(), 0);
    private volatile bool _vaultAvailable;
    private volatile bool _databaseAvailable = true;

    public StoredLogSettings Stored { get => _stored; set => _stored = value; }
    public LogSettings Settings => _stored.Settings;
    public bool VaultAvailable { get => _vaultAvailable; set => _vaultAvailable = value; }
    public bool DatabaseAvailable { get => _databaseAvailable; set => _databaseAvailable = value; }
    public DateTimeOffset? DatabaseDownSince { get; set; }
    public string? LastAlert { get; set; }
}
