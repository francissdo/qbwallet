namespace QBWallet.Application.Security;

public sealed record CryptoEnvelope(
    string AlgorithmId,
    int KeyVersion,
    byte[] Ciphertext,
    byte[] Nonce,
    byte[] AuthenticationTag,
    string WrappedDataKey);
