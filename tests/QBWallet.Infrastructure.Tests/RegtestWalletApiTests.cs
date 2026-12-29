using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using QBWallet.Application.Security;
using QBWallet.Infrastructure.Bitcoin;
using QBWallet.Infrastructure.Cryptography;
using QBWallet.Infrastructure.Identity;
using QBWallet.Infrastructure.Persistence;
using QBWallet.WebApi.Security;

namespace QBWallet.Infrastructure.Tests;

public sealed class RegtestWalletApiTests
{
    [SqlServerFact]
    public Task Persists_encrypted_wallet_using_sql_server() => ExercisePersistentWalletAsync(false);

    [FullRegtestFact]
    public Task Creates_and_recovers_with_sql_vault_and_regtest() => ExercisePersistentWalletAsync(true);

    private static async Task ExercisePersistentWalletAsync(bool useLiveServices)
    {
        var connectionString = Environment.GetEnvironmentVariable("QBWALLET_TEST_SQL")!;
        await using var factory = new WalletApiFactory(connectionString, useLiveServices);
        using var client = factory.CreateClient();
        var issuer = factory.Services.GetRequiredService<JwtTokenIssuer>();
        var user = new ApplicationUser { Id = Guid.NewGuid() };
        var recoveryUser = new ApplicationUser { Id = Guid.NewGuid() };
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WalletDbContext>();
            db.Users.AddRange(user, recoveryUser);
            await db.SaveChangesAsync();
        }

        try
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer", issuer.Issue(user, "mfa", false).Token);
            var response = await client.PostAsync("/api/wallet/regtest", null);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var created = await response.Content.ReadFromJsonAsync<CreateResponse>();
            Assert.NotNull(created);

            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<WalletDbContext>();
            var stored = await db.CryptoWallets.SingleAsync(wallet => wallet.Id == created.Wallet.Id);
            Assert.Equal(user.Id, stored.UserId);
            Assert.Equal(8, stored.RowVersion.Length);
            Assert.NotEqual(Encoding.UTF8.GetBytes(created.RecoveryPhrase), stored.EncryptedSeed);
            var provider = scope.ServiceProvider.GetRequiredService<ICryptoProviderFactory>().GetRequired(stored.AlgorithmId);
            var plaintext = await provider.DecryptAsync(new CryptoEnvelope(stored.AlgorithmId, stored.KeyVersion,
                stored.EncryptedSeed, stored.Nonce, stored.AuthenticationTag, stored.WrappedDataKey), stored.Id);
            try { Assert.Equal(created.RecoveryPhrase, Encoding.UTF8.GetString(plaintext)); }
            finally { CryptographicOperations.ZeroMemory(plaintext); }

            var duplicate = await client.PostAsJsonAsync("/api/wallet/regtest/recover", new { created.RecoveryPhrase });
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer", issuer.Issue(recoveryUser, "mfa", false).Token);
            var responseRecovery = await client.PostAsJsonAsync("/api/wallet/regtest/recover", new { created.RecoveryPhrase });
            Assert.Equal(HttpStatusCode.OK, responseRecovery.StatusCode);
            var recovered = await responseRecovery.Content.ReadFromJsonAsync<WalletResponse>();
            Assert.NotNull(recovered);
            Assert.Equal(created.Wallet.PublicAddress, recovered.PublicAddress);
        }
        finally
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<WalletDbContext>();
            var testUsers = await db.Users.Where(item => item.Id == user.Id || item.Id == recoveryUser.Id).ToListAsync();
            db.Users.RemoveRange(testUsers);
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Creates_and_recovers_wallets_only_for_mfa_users()
    {
        await using var factory = new WalletApiFactory();
        using var client = factory.CreateClient();
        var issuer = factory.Services.GetRequiredService<JwtTokenIssuer>();
        var user = new ApplicationUser { Id = Guid.NewGuid() };

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/wallet/regtest", null)).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", issuer.Issue(user, "password", true).Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/wallet/regtest", null)).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", issuer.Issue(user, "mfa", false).Token);
        var createdResponse = await client.PostAsync("/api/wallet/regtest", null);
        Assert.True(createdResponse.StatusCode == HttpStatusCode.OK, await createdResponse.Content.ReadAsStringAsync());
        var created = await createdResponse.Content.ReadFromJsonAsync<CreateResponse>();
        Assert.NotNull(created);
        Assert.NotEmpty(created.RecoveryPhrase);
        Assert.Equal("bitcoin-regtest", created.Wallet.Network);
        var listResponse = await client.GetAsync("/api/wallet");
        var listJson = await listResponse.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        Assert.DoesNotContain(created.RecoveryPhrase, listJson);
        Assert.DoesNotContain("encryptedSeed", listJson, StringComparison.OrdinalIgnoreCase);
        Assert.Single((await listResponse.Content.ReadFromJsonAsync<WalletResponse[]>())!);

        var duplicate = await client.PostAsJsonAsync("/api/wallet/regtest/recover", new { created.RecoveryPhrase });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var invalid = await client.PostAsJsonAsync("/api/wallet/regtest/recover", new { RecoveryPhrase = "invalid phrase" });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", issuer.Issue(new ApplicationUser { Id = Guid.NewGuid() }, "mfa", false).Token);
        var recoveredResponse = await client.PostAsJsonAsync("/api/wallet/regtest/recover", new { created.RecoveryPhrase });
        Assert.Equal(HttpStatusCode.OK, recoveredResponse.StatusCode);
        var recovered = await recoveredResponse.Content.ReadFromJsonAsync<WalletResponse>();
        Assert.NotNull(recovered);
        Assert.Equal(created.Wallet.PublicAddress, recovered.PublicAddress);
        Assert.NotEqual(created.Wallet.Id, recovered.Id);
        var otherUserWallets = await client.GetFromJsonAsync<WalletResponse[]>("/api/wallet");
        Assert.Single(otherUserWallets!);
        Assert.Equal(recovered.Id, otherUserWallets![0].Id);
    }

    private sealed record CreateResponse(WalletResponse Wallet, string RecoveryPhrase);
    private sealed record WalletResponse(Guid Id, string PublicAddress, string Network);

    private sealed class WalletApiFactory(string? connectionString = null, bool useLiveServices = false) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Development");
            builder.UseSetting("Authentication:Jwt:SigningKey", "test-only-signing-key-not-for-production-123");
            builder.UseSetting("Authentication:Jwt:Issuer", "test-issuer");
            builder.UseSetting("Authentication:Jwt:Audience", "test-audience");
            builder.UseSetting("ConnectionStrings:WalletDb", "Server=localhost;Database=test;Integrated Security=true");
            builder.UseSetting("Authentication:Google:ClientId", "test");
            builder.UseSetting("Authentication:Google:ClientSecret", "test");
            builder.UseSetting("Authentication:Facebook:AppId", "test");
            builder.UseSetting("Authentication:Facebook:AppSecret", "test");
            if (useLiveServices)
            {
                builder.UseSetting("Vault:Address", Environment.GetEnvironmentVariable("QBWALLET_TEST_VAULT_ADDRESS"));
                builder.UseSetting("Vault:Token", Environment.GetEnvironmentVariable("QBWALLET_TEST_VAULT_TOKEN"));
                builder.UseSetting("Vault:TransitKeyName", Environment.GetEnvironmentVariable("QBWALLET_TEST_VAULT_KEY"));
                builder.UseSetting("Vault:AllowInsecureLoopback", "true");
                builder.UseSetting("Bitcoin:Regtest:Enabled", "true");
                builder.UseSetting("Bitcoin:Regtest:RpcUrl", Environment.GetEnvironmentVariable("QBWALLET_TEST_RPC_URL"));
                builder.UseSetting("Bitcoin:Regtest:RpcUser", Environment.GetEnvironmentVariable("QBWALLET_TEST_RPC_USER"));
                builder.UseSetting("Bitcoin:Regtest:RpcPassword", Environment.GetEnvironmentVariable("QBWALLET_TEST_RPC_PASSWORD"));
            }
            var optionsBuilder = new DbContextOptionsBuilder<WalletDbContext>();
            if (connectionString is null)
                optionsBuilder.UseInMemoryDatabase(Guid.NewGuid().ToString());
            else
                optionsBuilder.UseSqlServer(connectionString);
            var options = optionsBuilder.Options;
            builder.ConfigureServices(services =>
            {
                services.UseTestVault();
                services.RemoveAll<WalletDbContext>();
                services.AddScoped(_ => new WalletDbContext(options));
                if (!useLiveServices)
                {
                    services.RemoveAll<IDataKeyProtector>();
                    services.AddSingleton<IDataKeyProtector, TestDataKeyProtector>();
                    services.RemoveAll<ICryptoProvider>();
                    services.AddSingleton<ICryptoProvider, AesGcmCryptoProvider>();
                    services.RemoveAll<RegtestNodeClient>();
                    services.AddSingleton(new RegtestNodeClient(true, "http://127.0.0.1:18443/", "user", "password",
                        new HttpClient(new StubHandler())));
                }
            });
        }

    }

    private sealed class SqlServerFactAttribute : FactAttribute
    {
        public SqlServerFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("QBWALLET_TEST_SQL")))
                Skip = "Set QBWALLET_TEST_SQL to a dedicated migrated test database.";
        }
    }

    private sealed class FullRegtestFactAttribute : FactAttribute
    {
        public FullRegtestFactAttribute()
        {
            string[] variables = ["QBWALLET_TEST_SQL", "QBWALLET_TEST_VAULT_ADDRESS", "QBWALLET_TEST_VAULT_TOKEN",
                "QBWALLET_TEST_VAULT_KEY", "QBWALLET_TEST_RPC_URL", "QBWALLET_TEST_RPC_USER", "QBWALLET_TEST_RPC_PASSWORD"];
            if (variables.Any(name => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(name))))
                Skip = "Configure dedicated SQL, Vault Transit, and regtest node test services.";
        }
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    $$"""{"result":{"chain":"regtest","blocks":0,"headers":0,"bestblockhash":"{{new string('0', 64)}}","difficulty":1,"mediantime":1,"verificationprogress":1,"chainwork":"{{new string('0', 64)}}","pruned":false},"error":null,"id":1}""",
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
}
