using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NBitcoin;
using QBWallet.Application.Security;
using QBWallet.Infrastructure.Bitcoin;
using QBWallet.Infrastructure.Cryptography;
using QBWallet.Infrastructure.Persistence;

namespace QBWallet.Infrastructure.Tests;

public sealed class RegtestWalletServiceTests
{
    [VaultFact]
    public async Task Creates_and_recovers_wallet_with_vault_transit()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Vault:Address"] = Environment.GetEnvironmentVariable("QBWALLET_TEST_VAULT_ADDRESS"),
            ["Vault:Token"] = Environment.GetEnvironmentVariable("QBWALLET_TEST_VAULT_TOKEN"),
            ["Vault:TransitKeyName"] = Environment.GetEnvironmentVariable("QBWALLET_TEST_VAULT_KEY"),
            ["Vault:AllowInsecureLoopback"] = "true"
        }).Build();
        await using var db = CreateDb();
        using var http = CreateNodeHttp("regtest");
        using var host = Host.CreateDefaultBuilder().UseEnvironment(Environments.Development).Build();
        var provider = new AesGcmCryptoProvider(new VaultTransitKeyProtector(config, host.Services.GetRequiredService<IHostEnvironment>()));
        var service = new RegtestWalletService(db, new CryptoProviderFactory([provider]), Node(http));

        var created = await service.CreateAsync(Guid.NewGuid());
        var recovered = await service.RecoverAsync(Guid.NewGuid(), created.RecoveryPhrase);
        Assert.Equal(created.Wallet.PublicAddress, recovered.PublicAddress);
        var wallet = created.Wallet;
        var plaintext = await provider.DecryptAsync(new CryptoEnvelope(
            wallet.AlgorithmId, wallet.KeyVersion, wallet.EncryptedSeed, wallet.Nonce,
            wallet.AuthenticationTag, wallet.WrappedDataKey), wallet.Id);
        try { Assert.Equal(created.RecoveryPhrase, Encoding.UTF8.GetString(plaintext)); }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }

    [Fact]
    public async Task Creation_encrypts_phrase_and_recovery_derives_the_same_address()
    {
        await using var db = CreateDb();
        using var http = CreateNodeHttp("regtest");
        var protector = new TestDataKeyProtector();
        var provider = new AesGcmCryptoProvider(protector);
        var service = new RegtestWalletService(db, new CryptoProviderFactory([provider]), Node(http));

        var created = await service.CreateAsync(Guid.NewGuid());
        var restored = await service.RecoverAsync(Guid.NewGuid(), created.RecoveryPhrase);

        Assert.Equal(24, created.RecoveryPhrase.Split(' ').Length);
        Assert.True(new Mnemonic(created.RecoveryPhrase, Wordlist.English).IsValidChecksum);
        Assert.Equal(created.Wallet.PublicAddress, restored.PublicAddress);
        Assert.Equal("bitcoin-regtest", restored.Network);
        Assert.Equal(Network.RegTest, BitcoinAddress.Create(restored.PublicAddress, Network.RegTest).Network);
        Assert.NotEqual(Encoding.UTF8.GetBytes(created.RecoveryPhrase), created.Wallet.EncryptedSeed);
        var wallet = created.Wallet;
        var decrypted = await provider.DecryptAsync(new CryptoEnvelope(
            wallet.AlgorithmId, wallet.KeyVersion, wallet.EncryptedSeed, wallet.Nonce,
            wallet.AuthenticationTag, wallet.WrappedDataKey), wallet.Id);
        try { Assert.Equal(created.RecoveryPhrase, Encoding.UTF8.GetString(decrypted)); }
        finally { CryptographicOperations.ZeroMemory(decrypted); }
    }

    [Theory]
    [InlineData("")]
    [InlineData("\uD800")]
    [InlineData("not a valid recovery phrase")]
    [InlineData("abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon")]
    public async Task Rejects_invalid_recovery_phrases(string phrase)
    {
        await using var db = CreateDb();
        using var http = CreateNodeHttp("regtest");
        var service = CreateService(db, http);

        await Assert.ThrowsAsync<InvalidRecoveryPhraseException>(() => service.RecoverAsync(Guid.NewGuid(), phrase));
        Assert.Empty(db.CryptoWallets);
    }

    [Fact]
    public async Task Does_not_register_the_same_wallet_twice_for_one_user()
    {
        await using var db = CreateDb();
        using var http = CreateNodeHttp("regtest");
        var service = CreateService(db, http);
        var userId = Guid.NewGuid();
        var created = await service.CreateAsync(userId);

        await Assert.ThrowsAsync<RegtestWalletExistsException>(() => service.RecoverAsync(userId, created.RecoveryPhrase));
        Assert.Single(db.CryptoWallets);
    }

    [Theory]
    [InlineData("main")]
    [InlineData("test")]
    public async Task Does_not_create_wallet_on_another_network(string network)
    {
        await using var db = CreateDb();
        using var http = CreateNodeHttp(network);
        var service = CreateService(db, http);

        await Assert.ThrowsAsync<RegtestNodeUnavailableException>(() => service.CreateAsync(Guid.NewGuid()));
        Assert.Empty(db.CryptoWallets);
    }

    [Fact]
    public async Task Does_not_create_wallet_when_node_is_disabled()
    {
        await using var db = CreateDb();
        using var http = CreateNodeHttp("regtest");
        var service = new RegtestWalletService(db, new CryptoProviderFactory([]),
            new RegtestNodeClient(false, null, null, null, http));

        await Assert.ThrowsAsync<RegtestNodeUnavailableException>(() => service.CreateAsync(Guid.NewGuid()));
        Assert.Empty(db.CryptoWallets);
    }

    [Fact]
    public async Task Clears_plaintext_and_does_not_save_when_encryption_fails()
    {
        await using var db = CreateDb();
        using var http = CreateNodeHttp("regtest");
        var provider = new FailingProvider();
        var service = new RegtestWalletService(db, new CryptoProviderFactory([provider]), Node(http));

        await Assert.ThrowsAsync<CryptographicException>(() => service.CreateAsync(Guid.NewGuid()));

        Assert.False(provider.Plaintext.IsEmpty);
        Assert.All(provider.Plaintext.ToArray(), value => Assert.Equal(0, value));
        Assert.Empty(db.CryptoWallets);
    }

    private static WalletDbContext CreateDb() => new(new DbContextOptionsBuilder<WalletDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static RegtestWalletService CreateService(WalletDbContext db, HttpClient http) =>
        new(db, new CryptoProviderFactory([new AesGcmCryptoProvider(new TestDataKeyProtector())]), Node(http));

    private static RegtestNodeClient Node(HttpClient http) =>
        new(true, "http://127.0.0.1:18443/", "user", "password", http);

    private static HttpClient CreateNodeHttp(string network) => new(new StubHandler(network));

    private sealed class StubHandler(string network) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    $$"""{"result":{"chain":"{{network}}","blocks":0,"headers":0,"bestblockhash":"{{new string('0', 64)}}","difficulty":1,"mediantime":1,"verificationprogress":1,"chainwork":"{{new string('0', 64)}}","pruned":false},"error":null,"id":1}""",
                    Encoding.UTF8, "application/json")
            });
    }

    private sealed class TestDataKeyProtector : IDataKeyProtector
    {
        public Task<string> WrapAsync(ReadOnlyMemory<byte> dataKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(Convert.ToBase64String(dataKey.Span));

        public Task<byte[]> UnwrapAsync(string wrappedDataKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(Convert.FromBase64String(wrappedDataKey));
    }

    private sealed class FailingProvider : ICryptoProvider
    {
        public string AlgorithmId => "AES-256-GCM";
        public ReadOnlyMemory<byte> Plaintext { get; private set; }

        public Task<CryptoEnvelope> EncryptAsync(ReadOnlyMemory<byte> plaintext, Guid contextId, int keyVersion, CancellationToken cancellationToken = default)
        {
            Plaintext = plaintext;
            throw new CryptographicException("Test encryption failure.");
        }

        public Task<byte[]> DecryptAsync(CryptoEnvelope envelope, Guid contextId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class VaultFactAttribute : FactAttribute
    {
        public VaultFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("QBWALLET_TEST_VAULT_ADDRESS"))
                || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("QBWALLET_TEST_VAULT_TOKEN"))
                || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("QBWALLET_TEST_VAULT_KEY")))
                Skip = "Set QBWALLET_TEST_VAULT_ADDRESS, QBWALLET_TEST_VAULT_TOKEN and QBWALLET_TEST_VAULT_KEY for an isolated test Vault.";
        }
    }
}
