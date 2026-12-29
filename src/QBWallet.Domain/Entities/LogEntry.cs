namespace QBWallet.Domain.Entities;

public sealed class LogEntry
{
    public const int CategoryLength = 200;
    public const int MessageLength = 4000;
    public const int ExceptionLength = 8000;
    public const int PathLength = 300;

    /// <summary>Assigned when the event happens, so a replayed entry is never stored twice.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTimeOffset AtUtc { get; set; } = DateTimeOffset.UtcNow;
    public int Level { get; set; }
    public string Category { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? Exception { get; set; }
    public int EventId { get; set; }
    public string? TraceId { get; set; }
    public Guid? UserId { get; set; }
    public string? Path { get; set; }
    public string Server { get; set; } = string.Empty;
}
