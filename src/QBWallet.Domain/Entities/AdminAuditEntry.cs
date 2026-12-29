namespace QBWallet.Domain.Entities;

/// <summary>Append-only record of an administrative change.</summary>
public sealed class AdminAuditEntry
{
    public const string AdminRole = "Admin";

    public long Id { get; set; }
    public DateTimeOffset AtUtc { get; set; } = DateTimeOffset.UtcNow;
    public Guid AdminId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string TargetType { get; set; } = string.Empty;
    public string TargetId { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
}
