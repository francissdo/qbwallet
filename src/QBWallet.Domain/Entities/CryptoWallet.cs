namespace QBWallet.Domain.Entities;

public sealed class CryptoWallet : AuditableEntity
{
    public Guid UserId { get; set; }
    public string PublicAddress { get; set; } = string.Empty;
    public string Network { get; set; } = "bitcoin-mainnet";
    public byte[] EncryptedSeed { get; set; } = [];
    public byte[] Nonce { get; set; } = [];
    public byte[] AuthenticationTag { get; set; } = [];
    public string WrappedDataKey { get; set; } = string.Empty;
    public string AlgorithmId { get; set; } = string.Empty;
    public int KeyVersion { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public ICollection<TransactionRecord> Transactions { get; set; } = new List<TransactionRecord>();
}
