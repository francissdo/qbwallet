namespace QBWallet.WebApi.Logging;

/// <summary>Takes the application offline while Vault cannot be used, and keeps the cached settings current.</summary>
public sealed class VaultMonitor(ISettingsVault vault, SystemStatus status, AlertService alerts,
    IConfiguration configuration, ILogger<VaultMonitor> logger) : BackgroundService
{
    private int _failures;
    private bool _checked;

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        // Know the state before the first request arrives.
        await CheckAsync(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = Math.Max(1, configuration.GetValue("Vault:CheckSeconds", 10));
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await CheckAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    public async Task CheckAsync(CancellationToken cancellationToken)
    {
        try
        {
            status.Stored = await vault.ReadAsync(cancellationToken);
            if (_checked && !status.VaultAvailable)
                logger.LogWarning("Vault is available again; the application is back online.");
            status.VaultAvailable = true;
            _failures = 0;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // One failed check can be a blip.
            if (++_failures >= 2 && status.VaultAvailable)
            {
                status.VaultAvailable = false;
                logger.LogCritical(exception, "Vault is unavailable; the application is offline.");
                _ = alerts.SendAsync("QBWallet is offline: Vault unavailable",
                    $"{Environment.MachineName} cannot use Vault, so the application is refusing requests.", 3, cancellationToken);
            }
            else if (!_checked)
            {
                logger.LogCritical(exception, "Vault is unavailable or not configured; the application is offline.");
            }
        }
        _checked = true;
    }
}

/// <summary>Watches the database, tells administrators when it goes away, and removes old log entries.</summary>
public sealed class DatabaseMonitor(ILogStore store, SystemStatus status, AlertService alerts, ILogger<DatabaseMonitor> logger)
    : BackgroundService
{
    private int _failures;
    private DateTimeOffset _nextPurge;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await CheckAsync(stoppingToken);
                // A first failure is confirmed quickly.
                var seconds = _failures == 1 ? 3 : status.Settings.DatabaseCheckSeconds;
                await Task.Delay(TimeSpan.FromSeconds(seconds), stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    public async Task CheckAsync(CancellationToken cancellationToken)
    {
        if (await store.IsAvailableAsync(cancellationToken))
        {
            _failures = 0;
            var downSince = status.DatabaseDownSince;
            status.DatabaseAvailable = true;
            status.DatabaseDownSince = null;
            await MaintainAsync(cancellationToken);
            if (downSince is not null)
            {
                logger.LogWarning("The database is available again after being offline since {Since:u}.", downSince);
                Alert("QBWallet: database is back online",
                    $"{Environment.MachineName} reached the database again. It was offline from {downSince:u}. "
                    + "Log entries saved on the server are being copied to the database.", cancellationToken);
            }
            return;
        }

        if (++_failures < 2 || !status.DatabaseAvailable)
            return;
        status.DatabaseAvailable = false;
        status.DatabaseDownSince = DateTimeOffset.UtcNow;
        logger.LogCritical("The database is unavailable. Log entries are being saved on this server.");
        Alert("QBWallet: database is offline",
            $"{Environment.MachineName} has been unable to reach the database since {status.DatabaseDownSince:u}. "
            + "Users will see errors. Logging continues in local files on the server and will be copied to the database later.",
            cancellationToken);
    }

    private void Alert(string subject, string body, CancellationToken cancellationToken)
    {
        // Sent in the background so a slow mail server does not delay the next check.
        if (status.Settings.AlertsEnabled)
            _ = alerts.SendAsync(subject, body, 3, cancellationToken);
    }

    private async Task MaintainAsync(CancellationToken cancellationToken)
    {
        try
        {
            alerts.KnownAdministrators = await store.AdministratorEmailsAsync(cancellationToken);
            // Only with settings read from Vault, so the default retention never removes history by mistake.
            if (DateTimeOffset.UtcNow < _nextPurge || !status.VaultAvailable)
                return;
            await store.PurgeAsync(DateTimeOffset.UtcNow.AddDays(-status.Settings.RetentionDays), cancellationToken);
            _nextPurge = DateTimeOffset.UtcNow.AddHours(1);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "Log maintenance failed.");
        }
    }
}
