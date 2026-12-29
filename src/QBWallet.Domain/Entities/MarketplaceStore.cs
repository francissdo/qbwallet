namespace QBWallet.Domain.Entities;

public sealed class MarketplaceStore : AuditableEntity
{
    public Guid OwnerId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public ICollection<MarketplaceProduct> Products { get; set; } = new List<MarketplaceProduct>();
}
