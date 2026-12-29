using System.Security.Cryptography;
using QBWallet.Application.Security;

namespace QBWallet.Infrastructure.Cryptography;

public sealed class ChaCha20Poly1305CryptoProvider(IDataKeyProtector dataKeyProtector)
    : AeadCryptoProvider(dataKeyProtector)
{
    public override string AlgorithmId => "CHACHA20-POLY1305";

    protected override void Encrypt(
        byte[] key,
        byte[] nonce,
        ReadOnlySpan<byte> plaintext,
        Span<byte> ciphertext,
        Span<byte> tag,
        ReadOnlySpan<byte> associatedData)
    {
        using var chacha = new ChaCha20Poly1305(key);
        chacha.Encrypt(nonce, plaintext, ciphertext, tag, associatedData);
    }

    protected override void Decrypt(
        byte[] key,
        byte[] nonce,
        ReadOnlySpan<byte> ciphertext,
        ReadOnlySpan<byte> tag,
        Span<byte> plaintext,
        ReadOnlySpan<byte> associatedData)
    {
        using var chacha = new ChaCha20Poly1305(key);
        chacha.Decrypt(nonce, ciphertext, tag, plaintext, associatedData);
    }
}
