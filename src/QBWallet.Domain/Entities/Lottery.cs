namespace QBWallet.Domain.Entities;

public enum LotteryStatus
{
    Open,
    Drawn,
    Cancelled
}

/// <summary>A pooled drawing played with practice credits. Credits have no cash or crypto value.</summary>
public sealed class Lottery : AuditableEntity
{
    public Guid CreatorId { get; set; }
    public string Title { get; set; } = string.Empty;
    public long TicketPrice { get; set; }
    public int TicketCount { get; set; }
    public int TicketsSold { get; set; }
    public int MaxTicketsPerUser { get; set; }
    // Share of the pool for 1st, 2nd, ... place. Always totals 100.
    public List<int> PrizePercents { get; set; } = [];
    // Copied at creation so players get the commission they were shown.
    public int CommissionBasisPoints { get; set; }
    public long CommissionFlatFee { get; set; }
    public string SeedHash { get; set; } = string.Empty;
    public string Seed { get; set; } = string.Empty;
    public LotteryStatus Status { get; set; }
    public DateTimeOffset? ClosedAtUtc { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();
    public ICollection<LotteryTicket> Tickets { get; set; } = new List<LotteryTicket>();

    public long Pool => TicketPrice * TicketCount;
}

public sealed class LotteryTicket
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid LotteryId { get; set; }
    public int Number { get; set; }
    public Guid BuyerId { get; set; }
    public Guid RequestId { get; set; }
    public string DisclaimerVersion { get; set; } = string.Empty;
    public DateTimeOffset PurchasedAtUtc { get; set; }
    public int? Place { get; set; }
    public long Prize { get; set; }
    public long Commission { get; set; }
}

public sealed class PracticeAccount
{
    public Guid UserId { get; set; }
    public long Balance { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();
}

/// <summary>Single row of lottery limits, editable directly in the database.</summary>
public sealed class LotterySettings
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;
    public long MaxPool { get; set; } = 10_000;
    public long StartingCredits { get; set; } = 1_000;
    // After this many days a ticket holder may cancel an unfilled pool.
    public int ExpiryDays { get; set; } = 30;
}
