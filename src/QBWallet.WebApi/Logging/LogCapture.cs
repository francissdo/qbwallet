using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using QBWallet.Domain.Entities;
using QBWallet.WebApi.Security;

namespace QBWallet.WebApi.Logging;

public sealed class LogQueue
{
    private readonly Channel<LogEntry> _channel;
    private long _dropped;

    public LogQueue() => _channel = Channel.CreateBounded<LogEntry>(
        new BoundedChannelOptions(20_000) { FullMode = BoundedChannelFullMode.DropWrite },
        _ => Interlocked.Increment(ref _dropped));

    public long Dropped => Interlocked.Read(ref _dropped);
    public void Add(LogEntry entry) => _channel.Writer.TryWrite(entry);

    public List<LogEntry> Take(int count)
    {
        var batch = new List<LogEntry>();
        while (batch.Count < count && _channel.Reader.TryRead(out var entry))
            batch.Add(entry);
        return batch;
    }
}

/// <summary>Stops the logging system from logging its own database traffic in a loop.</summary>
public static class LogSuppression
{
    private static readonly AsyncLocal<bool> Suppressed = new();
    public static bool Active => Suppressed.Value;

    public static async Task<T> RunAsync<T>(Func<Task<T>> action)
    {
        // An AsyncLocal set inside an async method does not leak back to the caller.
        Suppressed.Value = true;
        return await action();
    }
}

public static partial class LogRedactor
{
    [GeneratedRegex(@"(?i)\b(password|pwd|secret|client_secret|token|api_?key|signingkey)(\s*[=:]\s*)(""[^""]*""|'[^']*'|[^;,&\s""']+)")]
    private static partial Regex NamedSecret();

    [GeneratedRegex(@"(?i)\bBearer\s+[\w\-.~+/=]+|\beyJ[\w-]+\.[\w-]+\.[\w-]+|\bhv[sbr]\.[\w-]+")]
    private static partial Regex Credential();

    public static string Clean(string text, int maxLength)
    {
        var cleaned = NamedSecret().Replace(Credential().Replace(text, "***"), "$1$2***");
        return cleaned.Length > maxLength ? cleaned[..maxLength] : cleaned;
    }
}

[ProviderAlias("Database")]
public sealed class DatabaseLoggerProvider(LogQueue queue, SystemStatus status, IHttpContextAccessor accessor) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new QueueLogger(queue, status, accessor, categoryName);
    public void Dispose() { }

    private sealed class QueueLogger(LogQueue queue, SystemStatus status, IHttpContextAccessor accessor, string category) : ILogger
    {
        private readonly bool _ours = category.StartsWith("QBWallet", StringComparison.Ordinal);

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel)
        {
            var settings = status.Settings;
            return logLevel != LogLevel.None && !LogSuppression.Active
                && Enum.TryParse<LogLevel>(_ours ? settings.MinimumLevel : settings.FrameworkLevel, out var minimum)
                && logLevel >= minimum;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
                return;
            var context = accessor.HttpContext;
            var path = context?.Request.Path.Value;
            queue.Add(new LogEntry
            {
                Level = (int)logLevel,
                Category = LogRedactor.Clean(category, LogEntry.CategoryLength),
                Message = LogRedactor.Clean(formatter(state, exception), LogEntry.MessageLength),
                Exception = exception is null ? null : LogRedactor.Clean(exception.ToString(), LogEntry.ExceptionLength),
                EventId = eventId.Id,
                TraceId = Activity.Current?.TraceId.ToString() ?? context?.TraceIdentifier,
                UserId = context is not null && context.User.TryGetUserId(out var userId) ? userId : null,
                Path = path is { Length: > LogEntry.PathLength } ? path[..LogEntry.PathLength] : path,
                Server = Environment.MachineName
            });
        }
    }
}
