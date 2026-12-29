using System.Security.Cryptography;
using System.Text;
using QBWallet.Application.Security;

namespace QBWallet.Infrastructure.Cryptography;

public abstract class AeadCryptoProvider(IDataKeyProtector dataKeyProtector) : ICryptoProvider
{
    private const int KeySizeBytes = 32;
    private const int NonceSizeBytes = 12;
    private const int TagSizeBytes = 16;

    public abstract string AlgorithmId { get; }

    protected abstract void Encrypt(
        byte[] key,
        byte[] nonce,
        ReadOnlySpan<byte> plaintext,
        Span<byte> ciphertext,
        Span<byte> tag,
        ReadOnlySpan<byte> associatedData);

    protected abstract void Decrypt(
        byte[] key,
        byte[] nonce,
        ReadOnlySpan<byte> ciphertext,
        ReadOnlySpan<byte> tag,
        Span<byte> plaintext,
        ReadOnlySpan<byte> associatedData);

    public async Task<CryptoEnvelope> EncryptAsync(
        ReadOnlyMemory<byte> plaintext,
        Guid contextId,
        int keyVersion,
        CancellationToken cancellationToken = default)
    {
        if (keyVersion < 1)
            throw new ArgumentOutOfRangeException(nameof(keyVersion));

        var key = RandomNumberGenerator.GetBytes(KeySizeBytes);
        var nonce = RandomNumberGenerator.GetBytes(NonceSizeBytes);
        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[TagSizeBytes];
        var associatedData = BuildAssociatedData(contextId, keyVersion, AlgorithmId);

        try
        {
            Encrypt(key, nonce, plaintext.Span, ciphertext, tag, associatedData);
            var wrappedKey = await dataKeyProtector.WrapAsync(key, cancellationToken);
            return new CryptoEnvelope(AlgorithmId, keyVersion, ciphertext, nonce, tag, wrappedKey);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(associatedData);
        }
    }

    public async Task<byte[]> DecryptAsync(
        CryptoEnvelope envelope,
        Guid contextId,
        CancellationToken cancellationToken = default)
    {
        if (!string.Equals(envelope.AlgorithmId, AlgorithmId, StringComparison.Ordinal))
            throw new CryptographicException("The selected provider does not match the stored algorithm.");
        if (envelope.KeyVersion < 1 || envelope.Nonce.Length != NonceSizeBytes ||
            envelope.AuthenticationTag.Length != TagSizeBytes)
            throw new CryptographicException("The encrypted wallet material has invalid metadata.");

        var key = await dataKeyProtector.UnwrapAsync(envelope.WrappedDataKey, cancellationToken);
        var plaintext = new byte[envelope.Ciphertext.Length];
        var associatedData = BuildAssociatedData(contextId, envelope.KeyVersion, envelope.AlgorithmId);
        var decrypted = false;

        try
        {
            if (key.Length != KeySizeBytes)
                throw new CryptographicException("The unwrapped data key has an invalid length.");

            Decrypt(key, envelope.Nonce, envelope.Ciphertext, envelope.AuthenticationTag, plaintext, associatedData);
            decrypted = true;
            return plaintext;
        }
        finally
        {
            if (!decrypted)
                CryptographicOperations.ZeroMemory(plaintext);
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(associatedData);
        }
    }

    private static byte[] BuildAssociatedData(Guid contextId, int keyVersion, string algorithmId) =>
        Encoding.UTF8.GetBytes($"{contextId:N}|{keyVersion}|{algorithmId}");
}
