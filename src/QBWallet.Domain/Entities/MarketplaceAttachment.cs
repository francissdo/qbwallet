namespace QBWallet.Domain.Entities;

public sealed class MarketplaceAttachment
{
    public Guid ProductId { get; set; }
    public MarketplaceProduct Product { get; set; } = null!;
    public string FileName { get; set; } = string.Empty;
    public byte[] Content { get; set; } = [];
}
