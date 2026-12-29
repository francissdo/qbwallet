namespace QBWallet.WebApi.Logging;

/// <summary>Sends queued entries to the database, or to the local spool while it cannot take them.</summary>
public sealed class LogWriter(LogQueue queue, LogSpool spool, ILogStore store, SystemStatus status, ILogger<LogWriter> logger)
    : BackgroundService
{
    private const int BatchSize = 200;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await SafeFlushAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await SafeFlushAsync(cancellationToken);
    }

    public async Task FlushAsync(CancellationToken cancellationToken)
    {
        var databaseWorks = status.DatabaseAvailable;
        for (var batch = queue.Take(BatchSize); batch.Count > 0; batch = queue.Take(BatchSize))
        {
            if (databaseWorks)
            {
                try
                {
                    await store.WriteAsync(batch, replay: false, cancellationToken);
                    continue;
                }
                catch (Exception exception)
                {
                    databaseWorks = false;
                    logger.LogDebug(exception, "Log entries could not be written to the database.");
                }
            }
            // Not cancellable: this is the last place to keep the entries.
            await spool.AppendAsync(batch, status.Settings.MaxSpoolMegabytes * 1024L * 1024, CancellationToken.None);
        }

        if (!databaseWorks)
            return;
        foreach (var file in spool.Files())
        {
            var entries = await spool.ReadAsync(file, cancellationToken);
            try
            {
                await store.WriteAsync(entries, replay: true, cancellationToken);
            }
            catch (Exception exception)
            {
                logger.LogDebug(exception, "Spooled log entries are still waiting for the database.");
                return;
            }
            file.Delete();
        }
    }

    private async Task SafeFlushAsync(CancellationToken cancellationToken)
    {
        try
        {
            await FlushAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A full disk or locked file must not stop the writer. This also reaches the console.
            logger.LogError(exception, "The log writer could not save entries.");
        }
    }
}
