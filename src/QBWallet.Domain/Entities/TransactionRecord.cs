namespace QBWallet.Domain.Entities;

public sealed class TransactionRecord : AuditableEntity
{
    public Guid CryptoWalletId { get; set; }
    public string TransactionId { get; set; } = string.Empty;
    public string Direction { get; set; } = string.Empty;
    public long AmountSatoshis { get; set; }
    public string Status { get; set; } = "Pending";

    public CryptoWallet Wallet { get; set; } = null!;
}
