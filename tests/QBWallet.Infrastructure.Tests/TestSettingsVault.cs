using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using QBWallet.WebApi.Logging;

namespace QBWallet.Infrastructure.Tests;

internal sealed class TestSettingsVault : ISettingsVault
{
    public StoredLogSettings Stored { get; private set; } = new(new LogSettings(), 0);
    public bool Fails { get; set; }

    public Task<StoredLogSettings> ReadAsync(CancellationToken cancellationToken) =>
        Fails ? throw new HttpRequestException("Vault is down.") : Task.FromResult(Stored);

    public Task<int?> WriteAsync(LogSettings settings, int expectedVersion, CancellationToken cancellationToken)
    {
        if (expectedVersion != Stored.Version)
            return Task.FromResult<int?>(null);
        Stored = new StoredLogSettings(settings, expectedVersion + 1);
        return Task.FromResult<int?>(Stored.Version);
    }
}

internal static class TestVaultExtensions
{
    /// <summary>Replaces Vault, which API hosts need to be online, and keeps spool files out of the source tree.</summary>
    public static void UseTestVault(this IServiceCollection services)
    {
        services.RemoveAll<ISettingsVault>();
        services.AddSingleton<TestSettingsVault>();
        services.AddSingleton<ISettingsVault>(provider => provider.GetRequiredService<TestSettingsVault>());
        services.RemoveAll<LogSpool>();
        services.AddSingleton(new LogSpool(Path.Combine(Path.GetTempPath(), "qbwallet-tests", Guid.NewGuid().ToString("N"))));
    }
}
