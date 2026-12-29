using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using QBWallet.Application.Security;
using VaultSharp;
using VaultSharp.V1.SecretsEngines.Transit;
using VaultSharp.V1.AuthMethods.Token;

namespace QBWallet.Infrastructure.Cryptography;

public sealed class VaultTransitCryptoProvider : ICryptoProvider
{
    private readonly IVaultClient _client;
    private readonly string _keyName;
    private readonly string _mountPoint;

    public VaultTransitCryptoProvider(IConfiguration configuration)
    {
        var address = Required(configuration, "Vault:Address");
        var token = Required(configuration, "Vault:Token");
        _keyName = Required(configuration, "Vault:TransitKeyName");
        _mountPoint = configuration["Vault:TransitMountPoint"] ?? "transit";
        _client = new VaultClient(new VaultClientSettings(address, new TokenAuthMethodInfo(token)));
    }

    public string AlgorithmId => "VAULT-TRANSIT";

    public async Task<CryptoEnvelope> EncryptAsync(
        ReadOnlyMemory<byte> plaintext,
        Guid contextId,
        int keyVersion,
        CancellationToken cancellationToken = default)
    {
        if (keyVersion < 1)
            throw new ArgumentOutOfRangeException(nameof(keyVersion));
        cancellationToken.ThrowIfCancellationRequested();

        var payload = JsonSerializer.SerializeToUtf8Bytes(new TransitPayload(
            contextId,
            keyVersion,
            Convert.ToBase64String(plaintext.Span)));
        try
        {
            var response = await _client.V1.Secrets.Transit.EncryptAsync(
                _keyName,
                new EncryptRequestOptions { Base64EncodedPlainText = Convert.ToBase64String(payload) },
                mountPoint: _mountPoint);
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(response.Data.CipherText))
                throw new CryptographicException("Vault Transit returned an empty ciphertext.");

            return new CryptoEnvelope(
                AlgorithmId,
                keyVersion,
                Encoding.UTF8.GetBytes(response.Data.CipherText),
                [],
                [],
                string.Empty);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(payload);
        }
    }

    public async Task<byte[]> DecryptAsync(
        CryptoEnvelope envelope,
        Guid contextId,
        CancellationToken cancellationToken = default)
    {
        if (!string.Equals(envelope.AlgorithmId, AlgorithmId, StringComparison.Ordinal) ||
            envelope.KeyVersion < 1)
            throw new CryptographicException("The selected provider does not match the stored algorithm.");

        cancellationToken.ThrowIfCancellationRequested();
        var cipherText = Encoding.UTF8.GetString(envelope.Ciphertext);
        var response = await _client.V1.Secrets.Transit.DecryptAsync(
            _keyName,
            new DecryptRequestOptions { CipherText = cipherText },
            mountPoint: _mountPoint);
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var payloadBytes = Convert.FromBase64String(response.Data.Base64EncodedPlainText);
            try
            {
                var payload = JsonSerializer.Deserialize<TransitPayload>(payloadBytes)
                    ?? throw new CryptographicException("Vault Transit returned an invalid payload.");
                if (payload.ContextId != contextId || payload.KeyVersion != envelope.KeyVersion)
                    throw new CryptographicException("The encrypted wallet material belongs to another context or key version.");

                return Convert.FromBase64String(payload.PayloadBase64);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(payloadBytes);
            }
        }
        catch (FormatException exception)
        {
            throw new CryptographicException("Vault Transit returned an invalid payload encoding.", exception);
        }
    }

    private static string Required(IConfiguration configuration, string key) =>
        !string.IsNullOrWhiteSpace(configuration[key])
            ? configuration[key]!
            : throw new InvalidOperationException($"Required configuration '{key}' is missing.");

    private sealed record TransitPayload(Guid ContextId, int KeyVersion, string PayloadBase64);
}
