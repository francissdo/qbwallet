using QBWallet.Application.Security;

namespace QBWallet.Infrastructure.Cryptography;

public sealed class CryptoProviderFactory(IEnumerable<ICryptoProvider> providers) : ICryptoProviderFactory
{
    private readonly IReadOnlyDictionary<string, ICryptoProvider> _providers =
        providers.ToDictionary(provider => provider.AlgorithmId, StringComparer.Ordinal);

    public ICryptoProvider GetRequired(string algorithmId) =>
        _providers.TryGetValue(algorithmId, out var provider)
            ? provider
            : throw new NotSupportedException($"Crypto algorithm '{algorithmId}' is not registered.");
}
