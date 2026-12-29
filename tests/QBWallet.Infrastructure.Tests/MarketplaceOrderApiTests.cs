using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using QBWallet.Infrastructure.Identity;
using QBWallet.Infrastructure.Persistence;
using QBWallet.WebApi.Controllers;
using QBWallet.WebApi.Security;

namespace QBWallet.Infrastructure.Tests;

public sealed class MarketplaceOrderApiTests
{
    [Fact]
    public async Task Checkout_records_commission_reserves_stock_and_is_idempotent()
    {
        await using var factory = new OrderFactory();
        using var seller = factory.ClientFor(Guid.NewGuid());
        using var buyer = factory.ClientFor(Guid.NewGuid());
        var product = await ListProductAsync(seller, priceCents: 1999, stock: 3);
        var checkout = new { requestId = Guid.NewGuid(), items = new[] { new { productId = product.Id, quantity = 2, expectedPriceCents = 1999 } } };

        var first = await buyer.PostAsJsonAsync("/api/marketplace/orders", checkout);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var order = Assert.Single((await first.Content.ReadFromJsonAsync<OrderSummary[]>())!);
        Assert.Equal(3998, order.SubtotalCents);
        Assert.Equal(200, order.PlatformFeeCents);

        var retry = await buyer.PostAsJsonAsync("/api/marketplace/orders", checkout);
        Assert.Equal(order.Id, Assert.Single((await retry.Content.ReadFromJsonAsync<OrderSummary[]>())!).Id);
        Assert.Equal(1, (await StockAsync(seller)).Stock);

        var sales = await seller.GetFromJsonAsync<SalesReport>("/api/marketplace/store/orders");
        Assert.Equal((1, 3998L, 200L, 3798L), (sales!.OrderCount, sales.GrossCents, sales.PlatformFeeCents, sales.NetCents));
        Assert.Single((await buyer.GetFromJsonAsync<OrderSummary[]>("/api/marketplace/orders"))!);
    }

    [Fact]
    public async Task Checkout_rejects_oversell_changed_price_own_store_and_invalid_items()
    {
        await using var factory = new OrderFactory();
        using var seller = factory.ClientFor(Guid.NewGuid());
        using var buyer = factory.ClientFor(Guid.NewGuid());
        var product = await ListProductAsync(seller, priceCents: 500, stock: 1);
        object Order(int quantity, long price) => new { requestId = Guid.NewGuid(), items = new[] { new { productId = product.Id, quantity, expectedPriceCents = price } } };

        Assert.Equal(HttpStatusCode.Conflict, (await buyer.PostAsJsonAsync("/api/marketplace/orders", Order(2, 500))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await buyer.PostAsJsonAsync("/api/marketplace/orders", Order(1, 400))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await buyer.PostAsJsonAsync("/api/marketplace/orders", Order(0, 500))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await seller.PostAsJsonAsync("/api/marketplace/orders", Order(1, 500))).StatusCode);
        Assert.Equal(1, (await StockAsync(seller)).Stock);
    }

    [Fact]
    public async Task Cancel_restocks_once_and_only_parties_can_act()
    {
        await using var factory = new OrderFactory();
        using var seller = factory.ClientFor(Guid.NewGuid());
        using var buyer = factory.ClientFor(Guid.NewGuid());
        using var stranger = factory.ClientFor(Guid.NewGuid());
        var product = await ListProductAsync(seller, priceCents: 500, stock: 2);
        var placed = await buyer.PostAsJsonAsync("/api/marketplace/orders",
            new { requestId = Guid.NewGuid(), items = new[] { new { productId = product.Id, quantity = 2, expectedPriceCents = 500 } } });
        var order = Assert.Single((await placed.Content.ReadFromJsonAsync<OrderSummary[]>())!);

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PostAsync($"/api/marketplace/orders/{order.Id}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await buyer.PostAsync($"/api/marketplace/store/orders/{order.Id}/fulfill", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await buyer.PostAsync($"/api/marketplace/orders/{order.Id}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await seller.PostAsync($"/api/marketplace/orders/{order.Id}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await seller.PostAsync($"/api/marketplace/store/orders/{order.Id}/fulfill", null)).StatusCode);
        Assert.Equal(2, (await StockAsync(seller)).Stock);
        Assert.Equal(0, (await seller.GetFromJsonAsync<SalesReport>("/api/marketplace/store/orders"))!.GrossCents);
    }

    [Fact]
    public async Task Repeated_invalid_authenticator_codes_lock_the_account()
    {
        await using var factory = new OrderFactory();
        var user = new ApplicationUser { Id = Guid.NewGuid(), UserName = "locked", Email = "locked@example.test" };
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.True((await users.CreateAsync(user)).Succeeded);
            await users.ResetAuthenticatorKeyAsync(user);
            for (var attempt = 0; attempt < 4; attempt++)
                await users.AccessFailedAsync(user);
        }
        using var client = factory.ClientFor(user.Id, pending: true);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/mfa/verify", new { code = "000000" })).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PostAsJsonAsync("/api/auth/mfa/verify", new { code = "000000" })).StatusCode);
    }

    [SqlOrderFact]
    public async Task Orders_persist_and_report_in_sql_server()
    {
        await using var factory = new OrderFactory(Environment.GetEnvironmentVariable("QBWALLET_TEST_SQL"));
        var sellerUser = NewUser();
        var buyerUser = NewUser();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WalletDbContext>();
            db.Users.AddRange(sellerUser, buyerUser);
            await db.SaveChangesAsync();
        }
        using var seller = factory.ClientFor(sellerUser.Id);
        using var buyer = factory.ClientFor(buyerUser.Id);
        try
        {
            var empty = await seller.GetFromJsonAsync<SalesReport>("/api/marketplace/store/orders");
            Assert.Equal(0, empty!.GrossCents);
            var product = await ListProductAsync(seller, priceCents: 1000, stock: 2);
            var placed = await buyer.PostAsJsonAsync("/api/marketplace/orders",
                new { requestId = Guid.NewGuid(), items = new[] { new { productId = product.Id, quantity = 1, expectedPriceCents = 1000 } } });
            Assert.Equal(HttpStatusCode.OK, placed.StatusCode);
            var order = Assert.Single((await placed.Content.ReadFromJsonAsync<OrderSummary[]>())!);
            var sales = await seller.GetFromJsonAsync<SalesReport>("/api/marketplace/store/orders");
            Assert.Equal((1000L, 50L), (sales!.GrossCents, sales.PlatformFeeCents));
            Assert.Equal(HttpStatusCode.OK, (await buyer.PostAsync($"/api/marketplace/orders/{order.Id}/cancel", null)).StatusCode);
            Assert.Equal(2, (await StockAsync(seller)).Stock);
        }
        finally
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<WalletDbContext>();
            db.MarketplaceOrders.RemoveRange(db.MarketplaceOrders.Where(order => order.SellerId == sellerUser.Id));
            db.Users.RemoveRange(db.Users.Where(user => user.Id == sellerUser.Id || user.Id == buyerUser.Id));
            await db.SaveChangesAsync();
        }

        static ApplicationUser NewUser()
        {
            var id = Guid.NewGuid();
            return new ApplicationUser { Id = id, UserName = id.ToString("N") };
        }
    }

    private static async Task<ProductSummary> ListProductAsync(HttpClient seller, long priceCents, int stock)
    {
        Assert.Equal(HttpStatusCode.OK, (await seller.PostAsJsonAsync("/api/marketplace/store", new { name = "Store" })).StatusCode);
        var created = await seller.PostAsJsonAsync("/api/marketplace/store/products", new { name = "Item", priceCents, stock });
        return (await created.Content.ReadFromJsonAsync<ProductSummary>())!;
    }

    private static async Task<ProductSummary> StockAsync(HttpClient seller) =>
        Assert.Single((await seller.GetFromJsonAsync<ProductPage>("/api/marketplace/store/products"))!.Items);

    private sealed class SqlOrderFactAttribute : FactAttribute
    {
        public SqlOrderFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("QBWALLET_TEST_SQL")))
                Skip = "Set QBWALLET_TEST_SQL to a dedicated migrated test database.";
        }
    }

    private sealed class OrderFactory(string? connectionString = null) : WebApplicationFactory<Program>
    {
        public HttpClient ClientFor(Guid userId, bool pending = false)
        {
            var client = CreateClient();
            var token = Services.GetRequiredService<JwtTokenIssuer>()
                .Issue(new ApplicationUser { Id = userId }, pending ? "oauth" : "mfa", pending).Token;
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
            });
        }
    }
}
