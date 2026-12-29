using System.Net;
using QBWallet.Infrastructure.Cryptography;
using VaultSharp;
using VaultSharp.Core;

namespace QBWallet.WebApi.Logging;

/// <param name="Version">The Vault secret version; 0 when nothing has been saved yet.</param>
public sealed record StoredLogSettings(LogSettings Settings, int Version);

public interface ISettingsVault
{
    /// <summary>Throws when Vault cannot be used, which takes the application offline.</summary>
    Task<StoredLogSettings> ReadAsync(CancellationToken cancellationToken);

    /// <returns>Null when someone else saved first.</returns>
    Task<int?> WriteAsync(LogSettings settings, int expectedVersion, CancellationToken cancellationToken);
}

public sealed class SettingsVault(IConfiguration configuration, IHostEnvironment environment) : ISettingsVault
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private IVaultClient? _client;

    private IVaultClient Client => _client ??= VaultClientFactory.Create(configuration, environment, Timeout);
    private string Mount => configuration["Vault:KvMountPoint"] ?? "secret";
    private string SecretPath => (configuration["Vault:ConfigPath"] ?? "qbwallet") + "/logging";

    public async Task<StoredLogSettings> ReadAsync(CancellationToken cancellationToken)
    {
        try
        {
            var secret = await Client.V1.Secrets.KeyValue.V2.ReadSecretAsync<LogSettings>(SecretPath, mountPoint: Mount)
                .WaitAsync(Timeout, cancellationToken);
            return new StoredLogSettings(secret.Data.Data, secret.Data.Metadata.Version);
        }
        catch (VaultApiException exception) when (exception.HttpStatusCode == HttpStatusCode.NotFound)
        {
            return new StoredLogSettings(new LogSettings(), 0);
        }
    }

    public async Task<int?> WriteAsync(LogSettings settings, int expectedVersion, CancellationToken cancellationToken)
    {
        try
        {
            var written = await Client.V1.Secrets.KeyValue.V2.WriteSecretAsync(SecretPath, settings, expectedVersion, Mount)
                .WaitAsync(Timeout, cancellationToken);
            return written.Data.Version;
        }
        catch (VaultApiException exception) when (exception.HttpStatusCode == HttpStatusCode.BadRequest
            && exception.Message.Contains("check-and-set", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
    }
}
