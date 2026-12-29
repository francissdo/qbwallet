namespace QBWallet.Domain.Entities;

public sealed class MarketplaceProduct : AuditableEntity
{
    public Guid StoreId { get; set; }
    public MarketplaceStore Store { get; set; } = null!;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public long PriceCents { get; set; }
    public int Stock { get; set; }
    public Guid Revision { get; set; } = Guid.NewGuid();
    public MarketplaceAttachment? Attachment { get; set; }
}
