using System.Security.Cryptography;
using QBWallet.Application.Security;

namespace QBWallet.Infrastructure.Cryptography;

public sealed class AesGcmCryptoProvider(IDataKeyProtector dataKeyProtector)
    : AeadCryptoProvider(dataKeyProtector)
{
    public override string AlgorithmId => "AES-256-GCM";

    protected override void Encrypt(
        byte[] key,
        byte[] nonce,
        ReadOnlySpan<byte> plaintext,
        Span<byte> ciphertext,
        Span<byte> tag,
        ReadOnlySpan<byte> associatedData)
    {
        using var aes = new AesGcm(key, tag.Length);
        aes.Encrypt(nonce, plaintext, ciphertext, tag, associatedData);
    }

    protected override void Decrypt(
        byte[] key,
        byte[] nonce,
        ReadOnlySpan<byte> ciphertext,
        ReadOnlySpan<byte> tag,
        Span<byte> plaintext,
        ReadOnlySpan<byte> associatedData)
    {
        using var aes = new AesGcm(key, tag.Length);
        aes.Decrypt(nonce, ciphertext, tag, plaintext, associatedData);
    }
}
