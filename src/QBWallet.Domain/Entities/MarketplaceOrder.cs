namespace QBWallet.Domain.Entities;

public enum MarketplaceOrderStatus
{
    Placed,
    Fulfilled,
    Cancelled
}

/// <summary>A test order. No payment is collected.</summary>
public sealed class MarketplaceOrder : AuditableEntity
{
    public Guid RequestId { get; set; }
    public Guid BuyerId { get; set; }
    public Guid SellerId { get; set; }
    public Guid StoreId { get; set; }
    public string StoreName { get; set; } = string.Empty;
    public long SubtotalCents { get; set; }
    public long PlatformFeeCents { get; set; }
    public MarketplaceOrderStatus Status { get; set; }
    public ICollection<MarketplaceOrderLine> Lines { get; set; } = new List<MarketplaceOrderLine>();
}

public sealed class MarketplaceOrderLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    // Name and price are copied so order history survives later product edits or removal.
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public long UnitPriceCents { get; set; }
    public int Quantity { get; set; }
}
