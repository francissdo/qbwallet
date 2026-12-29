using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using QBWallet.Domain.Entities;
using QBWallet.Infrastructure.Identity;
using QBWallet.Infrastructure.Persistence;
using QBWallet.WebApi.Controllers;
using QBWallet.WebApi.Security;

namespace QBWallet.Infrastructure.Tests;

public sealed class LotteryApiTests
{
    private const string Version = LotteryController.DisclaimerVersion;

    [Fact]
    public void Draw_matches_the_browser_verifier_vector()
    {
        var seed = new string('a', 64);
        var id = Guid.Parse("11111111-2222-3333-4444-555555555555");

        Assert.Equal("e0e77a507412b120f6ede61f62295b1a7b2ff19d3dcc8f7253e51663470c888e", LotteryDraw.Hash(seed));
        var winners = LotteryDraw.Winners(seed, id, 10, 3);
        // Same vector as LotteryPage.test.tsx, computed independently.
        Assert.Equal([7, 4, 5], winners);
        Assert.Equal([1, 2, 3, 4, 5], LotteryDraw.Winners(seed, id, 5, 5).Order());
        Assert.Equal([68L, 33L], LotteryDraw.Prizes(101, [67, 33]));
    }

    [Fact]
    public async Task Full_pool_draws_once_pays_prizes_and_takes_commission_from_winners()
    {
        await using var factory = new LotteryFactory();
        await factory.SeedAsync();
        await factory.UpdateAsync(async db =>
            (await db.CommissionRates.SingleAsync(rate => rate.Feature == CommissionRate.LotteryWinnings)).RateBasisPoints = 1_000);
        using var first = factory.ClientFor(Guid.NewGuid());
        using var second = factory.ClientFor(Guid.NewGuid());
        var lottery = await CreateAsync(first, price: 100, count: 4, perUser: 2, 75, 25);
        Assert.Null(lottery.Seed);
        // A later rate change does not apply to lotteries already on sale.
        await factory.UpdateAsync(async db =>
            (await db.CommissionRates.SingleAsync(rate => rate.Feature == CommissionRate.LotteryWinnings)).RateBasisPoints = 9_000);

        var purchase = new { requestId = Guid.NewGuid(), quantity = 2, disclaimerVersion = Version };
        Assert.Equal(HttpStatusCode.OK, (await first.PostAsJsonAsync($"/api/lottery/{lottery.Id}/tickets", purchase)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await first.PostAsJsonAsync($"/api/lottery/{lottery.Id}/tickets", purchase)).StatusCode);
        Assert.Equal(800, (await LobbyAsync(first)).Balance);
        Assert.Equal(HttpStatusCode.Conflict, (await BuyAsync(first, lottery.Id, 1)).StatusCode);

        var last = await BuyAsync(second, lottery.Id, 2);
        var drawn = (await last.Content.ReadFromJsonAsync<LotterySummary>())!;
        Assert.Equal("Drawn", drawn.Status);
        Assert.Equal(LotteryDraw.Hash(drawn.Seed!), drawn.SeedHash);
        Assert.Equal(LotteryDraw.Winners(drawn.Seed!, drawn.Id, 4, 2), drawn.Winners.Select(winner => winner.TicketNumber));
        Assert.Equal([(300L, 30L), (100L, 10L)], drawn.Winners.Select(winner => (winner.Prize, winner.Commission)));
        // 2000 starting credits, minus the 40 commission.
        Assert.Equal(1960, (await LobbyAsync(first)).Balance + (await LobbyAsync(second)).Balance);
        Assert.Equal(HttpStatusCode.Conflict, (await BuyAsync(second, lottery.Id, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await first.PostAsync($"/api/lottery/{lottery.Id}/cancel", null)).StatusCode);
    }

    [Fact]
    public async Task Cancel_refunds_players_and_is_restricted_until_expiry()
    {
        await using var factory = new LotteryFactory();
        await factory.SeedAsync();
        using var creator = factory.ClientFor(Guid.NewGuid());
        using var player = factory.ClientFor(Guid.NewGuid());
        var lottery = await CreateAsync(creator, price: 50, count: 4, perUser: 4, 100);
        await BuyAsync(player, lottery.Id, 2);

        Assert.Equal(HttpStatusCode.Conflict, (await player.PostAsync($"/api/lottery/{lottery.Id}/cancel", null)).StatusCode);
        await factory.UpdateAsync(async db =>
        {
            var stored = await db.Lotteries.SingleAsync();
            stored.CreatedAtUtc = DateTimeOffset.UtcNow.AddDays(-31);
        });
        Assert.Equal(HttpStatusCode.OK, (await player.PostAsync($"/api/lottery/{lottery.Id}/cancel", null)).StatusCode);
        Assert.Equal(1000, (await LobbyAsync(player)).Balance);
        Assert.Equal(HttpStatusCode.Conflict, (await creator.PostAsync($"/api/lottery/{lottery.Id}/cancel", null)).StatusCode);
    }

    [Fact]
    public async Task Setup_and_purchase_enforce_disclaimer_database_limit_and_balance()
    {
        await using var factory = new LotteryFactory();
        await factory.SeedAsync();
        await factory.UpdateAsync(async db => (await db.LotterySettings.SingleAsync()).MaxPool = 5_000);
        using var client = factory.ClientFor(Guid.NewGuid());
        async Task<HttpStatusCode> Create(long price, int count, int[] prizes, string version = Version) =>
            (await client.PostAsJsonAsync("/api/lottery", new { title = "Pool", ticketPrice = price, ticketCount = count, maxTicketsPerUser = 1, prizePercents = prizes, disclaimerVersion = version })).StatusCode;

        Assert.Equal(HttpStatusCode.BadRequest, await Create(10, 10, [100], "old"));
        Assert.Equal(HttpStatusCode.BadRequest, await Create(501, 10, [100]));
        Assert.Equal(HttpStatusCode.BadRequest, await Create(long.MaxValue, 10, [100]));
        Assert.Equal(HttpStatusCode.BadRequest, await Create(10, 10, [60, 30]));
        Assert.Equal(HttpStatusCode.BadRequest, await Create(10, 2, [50, 30, 20]));
        Assert.Equal(HttpStatusCode.OK, await Create(2_500, 2, [100]));

        var expensive = (await LobbyAsync(client)).Lotteries.Single();
        Assert.Equal(HttpStatusCode.Conflict, (await BuyAsync(client, expensive.Id, 1)).StatusCode);
        var noConsent = await client.PostAsJsonAsync($"/api/lottery/{expensive.Id}/tickets", new { requestId = Guid.NewGuid(), quantity = 1 });
        Assert.Equal(HttpStatusCode.BadRequest, noConsent.StatusCode);
    }

    private static async Task<LotterySummary> CreateAsync(HttpClient client, long price, int count, int perUser, params int[] prizes)
    {
        var response = await client.PostAsJsonAsync("/api/lottery",
            new { title = "Pool", ticketPrice = price, ticketCount = count, maxTicketsPerUser = perUser, prizePercents = prizes, disclaimerVersion = Version });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<LotterySummary>())!;
    }

    private static Task<HttpResponseMessage> BuyAsync(HttpClient client, Guid id, int quantity) =>
        client.PostAsJsonAsync($"/api/lottery/{id}/tickets", new { requestId = Guid.NewGuid(), quantity, disclaimerVersion = Version });

    private static async Task<LotteryLobby> LobbyAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<LotteryLobby>("/api/lottery"))!;

    private sealed class LotteryFactory : WebApplicationFactory<Program>
    {
        private readonly DbContextOptions<WalletDbContext> _options =
            new DbContextOptionsBuilder<WalletDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

        // EnsureCreated applies the seeded commission rates and lottery settings.
        public async Task SeedAsync()
        {
            await using var db = new WalletDbContext(_options);
            await db.Database.EnsureCreatedAsync();
        }

        public async Task UpdateAsync(Func<WalletDbContext, Task> change)
        {
            await using var db = new WalletDbContext(_options);
            await change(db);
            // SaveChanges on the base class keeps a back-dated CreatedAtUtc.
            await db.SaveChangesAsync(acceptAllChangesOnSuccess: true);
        }

        public HttpClient ClientFor(Guid userId)
        {
            var client = CreateClient();
            var token = Services.GetRequiredService<JwtTokenIssuer>().Issue(new ApplicationUser { Id = userId }, "mfa", false).Token;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Authentication:Jwt:SigningKey", "test-only-signing-key-not-for-production-123");
            builder.UseSetting("Authentication:Jwt:Issuer", "test-issuer");
            builder.UseSetting("Authentication:Jwt:Audience", "test-audience");
            builder.UseSetting("ConnectionStrings:WalletDb", "Server=localhost;Database=test;Integrated Security=true");
            builder.UseSetting("Authentication:Google:ClientId", "test");
            builder.UseSetting("Authentication:Google:ClientSecret", "test");
            builder.UseSetting("Authentication:Facebook:AppId", "test");
            builder.UseSetting("Authentication:Facebook:AppSecret", "test");
            builder.ConfigureServices(services =>
            {
                services.UseTestVault();
                services.RemoveAll<WalletDbContext>();
                services.AddScoped(_ => new WalletDbContext(_options));
            });
        }
    }
}
