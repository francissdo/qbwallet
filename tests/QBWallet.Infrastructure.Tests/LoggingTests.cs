using Microsoft.Extensions.Logging.Abstractions;
using QBWallet.Domain.Entities;
using QBWallet.WebApi.Logging;

namespace QBWallet.Infrastructure.Tests;

public sealed class LoggingTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "qbwallet-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeStore _store = new();
    private readonly SystemStatus _status = new();

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task Entries_are_kept_on_the_server_until_the_database_returns_and_stored_once()
    {
        var queue = new LogQueue();
        var spool = new LogSpool(_directory);
        var writer = new LogWriter(queue, spool, _store, _status, NullLogger<LogWriter>.Instance);
        var first = new LogEntry { Message = "first" };
        var second = new LogEntry { Message = "second" };

        _store.Available = false;
        queue.Add(first);
        await writer.FlushAsync(default);
        _status.DatabaseAvailable = false;
        queue.Add(second);
        await writer.FlushAsync(default);
        Assert.Empty(_store.Entries);
        var file = Assert.Single(spool.Files());
        await File.AppendAllTextAsync(file.FullName, "{\"half a line");

        // As if the process stopped after saving the first entry but before deleting the file.
        _store.Entries.Add(first);
        _store.Available = true;
        _status.DatabaseAvailable = true;
        await writer.FlushAsync(default);

        Assert.Equal([first.Id, second.Id], _store.Entries.Select(entry => entry.Id));
        Assert.Empty(spool.Files());
    }

    [Fact]
    public async Task Spool_stays_within_its_size_limit_by_removing_the_oldest_files()
    {
        var spool = new LogSpool(_directory);
        foreach (var message in new[] { "old", "new" })
        {
            await spool.AppendAsync([new LogEntry { Message = message }], maxBytes: 1, default);
            // Reading closes the current file, so the next append starts another.
            await spool.ReadAsync(spool.Files()[^1], default);
        }

        var remaining = Assert.Single(spool.Files());
        Assert.Equal("new", Assert.Single(await spool.ReadAsync(remaining, default)).Message);
        Assert.Equal(1, spool.DiscardedFiles);
    }

    [Fact]
    public async Task Administrators_are_emailed_once_when_the_database_goes_and_once_when_it_returns()
    {
        var mailer = new FakeMailer();
        _status.Stored = new StoredLogSettings(new LogSettings
        {
            AlertRecipients = ["ops@example.test"],
            Smtp = new SmtpSettings { Host = "smtp.example.test", From = "alerts@example.test" }
        }, 1);
        var alerts = new AlertService(mailer, _status, NullLogger<AlertService>.Instance);
        var monitor = new DatabaseMonitor(_store, _status, alerts, NullLogger<DatabaseMonitor>.Instance);
        await monitor.CheckAsync(default);

        _store.Available = false;
        await monitor.CheckAsync(default);
        Assert.True(_status.DatabaseAvailable);
        await monitor.CheckAsync(default);
        await monitor.CheckAsync(default);
        Assert.False(_status.DatabaseAvailable);
        _store.Available = true;
        await monitor.CheckAsync(default);
        await monitor.CheckAsync(default);

        Assert.Equal(["QBWallet: database is offline", "QBWallet: database is back online"], mailer.Sent.Select(mail => mail.Subject));
        // The administrator's address was remembered from before the outage.
        Assert.All(mailer.Sent, mail => Assert.Equal(["ops@example.test", "admin@example.test"], mail.Recipients));
    }

    [Theory]
    [InlineData("Server=db;User Id=sa;Password=Hunter2!;Timeout=5", "Hunter2")]
    [InlineData("Authorization: Bearer abc.def-ghi", "abc.def")]
    [InlineData("callback?token=eyJhbGciOi.eyJzdWIiOi.c2lnbmF0dXJl", "eyJ")]
    [InlineData("Vault token hvs.CAESIJ1234 rejected", "CAESIJ")]
    public void Secrets_are_removed_from_log_text(string text, string secret) =>
        Assert.DoesNotContain(secret, LogRedactor.Clean(text, 200));

    private sealed class FakeStore : ILogStore
    {
        public bool Available { get; set; } = true;
        public List<LogEntry> Entries { get; } = [];

        public Task WriteAsync(IReadOnlyCollection<LogEntry> entries, bool replay, CancellationToken cancellationToken)
        {
            if (!Available)
                throw new TimeoutException();
            Entries.AddRange(replay ? entries.ExceptBy(Entries.Select(stored => stored.Id), entry => entry.Id).ToList() : entries);
            return Task.CompletedTask;
        }

        public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(Available);
        public Task<string[]> AdministratorEmailsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<string[]>(["admin@example.test"]);
        public Task PurgeAsync(DateTimeOffset olderThan, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeMailer : IAlertMailer
    {
        public List<(string Subject, string[] Recipients)> Sent { get; } = [];

        public Task SendAsync(SmtpSettings smtp, IReadOnlyCollection<string> recipients, string subject, string body,
            CancellationToken cancellationToken)
        {
            Sent.Add((subject, recipients.ToArray()));
            return Task.CompletedTask;
        }
    }
}
