using Microsoft.EntityFrameworkCore;
using QBWallet.Application.Security;
using QBWallet.Infrastructure.Persistence;

namespace QBWallet.Infrastructure.Cryptography;

public sealed class WalletKeyRotationService(
    WalletDbContext dbContext,
    CryptoMigrationService migrationService,
    ICryptoProviderFactory providers)
{
    public async Task<(string AlgorithmId, int KeyVersion)?> RotateAsync(
        Guid userId,
        Guid walletId,
        string targetAlgorithmId,
        CancellationToken cancellationToken = default)
    {
        _ = providers.GetRequired(targetAlgorithmId);
        var wallet = await dbContext.CryptoWallets
            .SingleOrDefaultAsync(
                item => item.Id == walletId && item.UserId == userId,
                cancellationToken);
        if (wallet is null)
            return null;

        var current = new CryptoEnvelope(
            wallet.AlgorithmId,
            wallet.KeyVersion,
            wallet.EncryptedSeed,
            wallet.Nonce,
            wallet.AuthenticationTag,
            wallet.WrappedDataKey);
        var nextVersion = checked(wallet.KeyVersion + 1);
        var rotated = await migrationService.ReencryptAsync(
            current,
            wallet.Id,
            targetAlgorithmId,
            nextVersion,
            cancellationToken);

        wallet.EncryptedSeed = rotated.Ciphertext;
        wallet.Nonce = rotated.Nonce;
        wallet.AuthenticationTag = rotated.AuthenticationTag;
        wallet.WrappedDataKey = rotated.WrappedDataKey;
        wallet.AlgorithmId = rotated.AlgorithmId;
        wallet.KeyVersion = rotated.KeyVersion;
        await dbContext.SaveChangesAsync(cancellationToken);

        return (wallet.AlgorithmId, wallet.KeyVersion);
    }
}
