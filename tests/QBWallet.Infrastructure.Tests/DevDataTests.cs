using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using QBWallet.Application.Security;
using QBWallet.DevData;
using QBWallet.Domain.Entities;
using QBWallet.Infrastructure.Cryptography;
using QBWallet.Infrastructure.Identity;
using QBWallet.Infrastructure.Persistence;

namespace QBWallet.Infrastructure.Tests;

public sealed class DevDataTests
{
    private const string LocalDb = @"Server=(localdb)\MSSQLLocalDB;Database=QBWalletDev;Integrated Security=true";

    [Theory]
    [InlineData("Development", LocalDb, "http://127.0.0.1:8200", true)]
    [InlineData("Development", "Server=tcp:localhost,1433;Database=QBWalletTest", null, true)]
    [InlineData("Production", LocalDb, null, false)]
    [InlineData("Staging", LocalDb, null, false)]
    [InlineData(null, LocalDb, null, false)]
    [InlineData("Development", "Server=sql.prod.example.com;Database=QBWalletDev", null, false)]
    [InlineData("Development", "Server=localhost.example.com;Database=QBWalletDev", null, false)]
    [InlineData("Development", "Server=localhost;Database=QBWallet", null, false)]
    [InlineData("Development", LocalDb, "https://vault.example.com", false)]
    public void Runs_only_against_a_local_development_setup(string? environment, string connection, string? vault, bool allowed) =>
        Assert.Equal(allowed, DevOnlyGuard.Check([environment], connection, vault) is null);

    [Fact]
    public async Task Mock_data_follows_application_rules_and_mock_codes_are_accepted()
    {
        var services = new ServiceCollection();
        var name = Guid.NewGuid().ToString();
        var root = new InMemoryDatabaseRoot();
        services.AddLogging();
        services.AddDataProtection();
        services.AddDbContext<WalletDbContext>(options => options.UseInMemoryDatabase(name, root));
        services.AddIdentityCore<ApplicationUser>().AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<WalletDbContext>().AddDefaultTokenProviders();
        services.AddSingleton<IDataKeyProtector, PlainKeyProtector>();
        services.AddSingleton<ICryptoProvider, AesGcmCryptoProvider>();
        services.AddSingleton<ICryptoProviderFactory, CryptoProviderFactory>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<WalletDbContext>();
        await db.Database.EnsureCreatedAsync();

        await new MockData(provider, 1).GenerateAsync(12, TextWriter.Null);

        Assert.Equal(12, await db.Users.CountAsync());
        Assert.Single(db.UserRoles);
        Assert.NotEmpty(db.CryptoWallets);
        var orders = await db.MarketplaceOrders.Include(order => order.Lines).ToListAsync();
        Assert.All(orders, order =>
        {
            Assert.Equal(order.Lines.Sum(line => line.UnitPriceCents * line.Quantity), order.SubtotalCents);
            Assert.Equal(CommissionRate.Calculate(order.SubtotalCents, CommissionRate.DefaultBasisPoints, 0), order.PlatformFeeCents);
            Assert.True(order.CreatedAtUtc < DateTimeOffset.UtcNow.AddMinutes(-30));
        });
        Assert.Equal([LotteryStatus.Open, LotteryStatus.Drawn, LotteryStatus.Cancelled],
            await db.Lotteries.Select(lottery => lottery.Status).Distinct().OrderBy(status => status).ToListAsync());

        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = (await manager.FindByEmailAsync(MockData.AdminEmail))!;
        var code = Totp.Code((await manager.GetAuthenticatorKeyAsync(admin))!, DateTimeOffset.UtcNow);
        Assert.True(await manager.VerifyTwoFactorTokenAsync(admin, TokenOptions.DefaultAuthenticatorProvider, code));

        await Assert.ThrowsAsync<InvalidOperationException>(() => new MockData(provider, 1).GenerateAsync(12, TextWriter.Null));
    }

    private sealed class PlainKeyProtector : IDataKeyProtector
    {
        public Task<string> WrapAsync(ReadOnlyMemory<byte> dataKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(Convert.ToBase64String(dataKey.Span));

        public Task<byte[]> UnwrapAsync(string wrappedDataKey, CancellationToken cancellationToken = default) =>
            Task.FromResult(Convert.FromBase64String(wrappedDataKey));
    }
}
