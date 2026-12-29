namespace QBWallet.Application.Security;

public interface ICryptoProvider
{
    string AlgorithmId { get; }

    Task<CryptoEnvelope> EncryptAsync(
        ReadOnlyMemory<byte> plaintext,
        Guid contextId,
        int keyVersion,
        CancellationToken cancellationToken = default);

    Task<byte[]> DecryptAsync(
        CryptoEnvelope envelope,
        Guid contextId,
        CancellationToken cancellationToken = default);
}
