namespace QBWallet.Application.Security;

public sealed class CryptoMigrationService(ICryptoProviderFactory providers)
{
    public async Task<CryptoEnvelope> ReencryptAsync(
        CryptoEnvelope current,
        Guid walletId,
        string targetAlgorithmId,
        int targetKeyVersion,
        CancellationToken cancellationToken = default)
    {
        var source = providers.GetRequired(current.AlgorithmId);
        var target = providers.GetRequired(targetAlgorithmId);
        var plaintext = await source.DecryptAsync(current, walletId, cancellationToken);

        try
        {
            return await target.EncryptAsync(plaintext, walletId, targetKeyVersion, cancellationToken);
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(plaintext);
        }
    }
}
