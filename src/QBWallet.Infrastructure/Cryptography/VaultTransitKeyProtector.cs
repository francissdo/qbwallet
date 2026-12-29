using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using QBWallet.Application.Security;
using VaultSharp;
using VaultSharp.V1.SecretsEngines.Transit;
using VaultSharp.V1.AuthMethods.Token;

namespace QBWallet.Infrastructure.Cryptography;

public sealed class VaultTransitKeyProtector : IDataKeyProtector
{
    private readonly IVaultClient _client;
    private readonly string _keyName;
    private readonly string _mountPoint;

    public VaultTransitKeyProtector(IConfiguration configuration)
    {
        var address = Required(configuration, "Vault:Address");
        var token = Required(configuration, "Vault:Token");
        _keyName = Required(configuration, "Vault:TransitKeyName");
        _mountPoint = configuration["Vault:TransitMountPoint"] ?? "transit";

        var settings = new VaultClientSettings(address, new TokenAuthMethodInfo(token));
        _client = new VaultClient(settings);
    }

    public async Task<string> WrapAsync(
        ReadOnlyMemory<byte> dataKey,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var plaintext = Convert.ToBase64String(dataKey.Span);
        var response = await _client.V1.Secrets.Transit.EncryptAsync(
            _keyName,
            new EncryptRequestOptions { Base64EncodedPlainText = plaintext },
            mountPoint: _mountPoint);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(response.Data.CipherText))
            throw new CryptographicException("Vault Transit returned an empty wrapped data key.");
        return response.Data.CipherText;
    }

    public async Task<byte[]> UnwrapAsync(
        string wrappedDataKey,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(wrappedDataKey))
            throw new CryptographicException("The wrapped data key is missing.");

        var response = await _client.V1.Secrets.Transit.DecryptAsync(
            _keyName,
            new DecryptRequestOptions { CipherText = wrappedDataKey },
            mountPoint: _mountPoint);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return Convert.FromBase64String(response.Data.Base64EncodedPlainText);
        }
        catch (FormatException exception)
        {
            throw new CryptographicException("Vault Transit returned an invalid data key.", exception);
        }
    }

    private static string Required(IConfiguration configuration, string key) =>
        !string.IsNullOrWhiteSpace(configuration[key])
            ? configuration[key]!
            : throw new InvalidOperationException($"Required configuration '{key}' is missing.");
}
