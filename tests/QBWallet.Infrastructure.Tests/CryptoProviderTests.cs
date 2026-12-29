using System.Security.Cryptography;
using System.Text;
using QBWallet.Application.Security;
using QBWallet.Infrastructure.Cryptography;

namespace QBWallet.Infrastructure.Tests;

public sealed class CryptoProviderTests
{
    [Theory]
    [InlineData("AES-256-GCM")]
    [InlineData("CHACHA20-POLY1305")]
    public async Task Provider_round_trips_and_authenticates_context(string algorithmId)
    {
        var protector = new TestDataKeyProtector();
        ICryptoProvider provider = algorithmId switch
        {
            "AES-256-GCM" => new AesGcmCryptoProvider(protector),
            "CHACHA20-POLY1305" => new ChaCha20Poly1305CryptoProvider(protector),
            _ => throw new ArgumentOutOfRangeException(nameof(algorithmId))
        };
        var walletId = Guid.NewGuid();
        var seed = Encoding.UTF8.GetBytes("test-only-seed-material");
        var envelope = await provider.EncryptAsync(seed, walletId, keyVersion: 1);

        var decrypted = await provider.DecryptAsync(envelope, walletId);
        Assert.Equal(seed, decrypted);
        CryptographicOperations.ZeroMemory(decrypted);

        await Assert.ThrowsAnyAsync<CryptographicException>(
            () => provider.DecryptAsync(envelope, Guid.NewGuid()));
    }

    [Fact]
    public async Task Migration_preserves_seed_and_increments_algorithm_version()
    {
        var protector = new TestDataKeyProtector();
        ICryptoProvider aes = new AesGcmCryptoProvider(protector);
        ICryptoProvider chacha = new ChaCha20Poly1305CryptoProvider(protector);
        var migration = new CryptoMigrationService(new CryptoProviderFactory([aes, chacha]));
        var walletId = Guid.NewGuid();
        var seed = RandomNumberGenerator.GetBytes(32);
        var current = await aes.EncryptAsync(seed, walletId, keyVersion: 4);

        var rotated = await migration.ReencryptAsync(
            current,
            walletId,
            chacha.AlgorithmId,
            targetKeyVersion: 5);

        Assert.Equal(chacha.AlgorithmId, rotated.AlgorithmId);
        Assert.Equal(5, rotated.KeyVersion);
        var decrypted = await chacha.DecryptAsync(rotated, walletId);
        Assert.Equal(seed, decrypted);
        CryptographicOperations.ZeroMemory(decrypted);
        CryptographicOperations.ZeroMemory(seed);
    }

    private sealed class TestDataKeyProtector : IDataKeyProtector
    {
        public Task<string> WrapAsync(
            ReadOnlyMemory<byte> dataKey,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Convert.ToBase64String(dataKey.Span));
        }

        public Task<byte[]> UnwrapAsync(
            string wrappedDataKey,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Convert.FromBase64String(wrappedDataKey));
        }
    }
}
