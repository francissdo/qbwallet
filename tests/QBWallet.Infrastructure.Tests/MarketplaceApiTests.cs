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

public sealed class MarketplaceApiTests
{
    [Fact]
    public async Task Uploads_are_limited_per_account()
    {
        await using var factory = new MarketplaceFactory();
        using var client = factory.CreateClient();
        var issuer = factory.Services.GetRequiredService<JwtTokenIssuer>();
        var seller = new ApplicationUser { Id = Guid.NewGuid() };
        Authorize(client, issuer, seller);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/marketplace/store", new { name = "Store" })).StatusCode);
        var created = await client.PostAsJsonAsync("/api/marketplace/store/products", new { name = "Item", priceCents = 100, stock = 1 });
        var product = await created.Content.ReadFromJsonAsync<ProductSummary>();
        Assert.NotNull(product);
        for (var index = 0; index < 5; index++)
        {
            using var upload = Upload([1], "item.bin");
            var response = await client.PutAsync($"/api/marketplace/store/products/{product.Id}/attachment?revision={product.Revision}", upload);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            product = await response.Content.ReadFromJsonAsync<ProductSummary>();
            Assert.NotNull(product);
        }

        using var limited = Upload([2], "item.bin");
        Assert.Equal(HttpStatusCode.TooManyRequests, (await client.PutAsync($"/api/marketplace/store/products/{product.Id}/attachment?revision={product.Revision}", limited)).StatusCode);
        Authorize(client, issuer, new ApplicationUser { Id = Guid.NewGuid() });
        using var otherUser = Upload([3], "item.bin");
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsync($"/api/marketplace/store/products/{product.Id}/attachment?revision={product.Revision}", otherUser)).StatusCode);
    }

    [Fact]
    public async Task Attachment_size_boundaries_are_enforced()
    {
        await using var factory = new MarketplaceFactory();
        using var client = factory.CreateClient();
        var seller = new ApplicationUser { Id = Guid.NewGuid() };
        Authorize(client, factory.Services.GetRequiredService<JwtTokenIssuer>(), seller);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/marketplace/store", new { name = "Store" })).StatusCode);
        var created = await client.PostAsJsonAsync("/api/marketplace/store/products", new { name = "Item", priceCents = 100, stock = 1 });
        var product = await created.Content.ReadFromJsonAsync<ProductSummary>();
        Assert.NotNull(product);

        using var empty = Upload([], "empty.bin");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsync($"/api/marketplace/store/products/{product.Id}/attachment?revision={product.Revision}", empty)).StatusCode);
        using var maximum = Upload(new byte[2_000_000], "maximum.bin");
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsync($"/api/marketplace/store/products/{product.Id}/attachment?revision={product.Revision}", maximum)).StatusCode);
        var downloaded = await client.GetByteArrayAsync($"/api/marketplace/store/products/{product.Id}/attachment");
        Assert.Equal(2_000_000, downloaded.Length);
    }

    [MarketplaceSqlFact]
    public async Task Persists_inventory_and_private_files_in_sql_server()
    {
        await using var factory = new MarketplaceFactory(Environment.GetEnvironmentVariable("QBWALLET_TEST_SQL")!);
        using var client = factory.CreateClient();
        var seller = new ApplicationUser { Id = Guid.NewGuid() };
        var issuer = factory.Services.GetRequiredService<JwtTokenIssuer>();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WalletDbContext>();
            db.Users.Add(seller);
            await db.SaveChangesAsync();
        }

        try
        {
            Authorize(client, issuer, seller);
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/marketplace/store", new { name = "Store" })).StatusCode);
            var response = await client.PostAsJsonAsync("/api/marketplace/store/products", new { name = "Item", priceCents = 100, stock = 2 });
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var product = await response.Content.ReadFromJsonAsync<ProductSummary>();
            Assert.NotNull(product);
            using var upload = Upload([1, 2, 3], "item.bin");
            var uploaded = await client.PutAsync($"/api/marketplace/store/products/{product.Id}/attachment?revision={product.Revision}", upload);
            Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
            var catalog = await client.GetFromJsonAsync<ProductPage>("/api/marketplace/store/products");
            Assert.NotNull(catalog);
            Assert.True(Assert.Single(catalog.Items).HasAttachment);
            Assert.Equal("item.bin", Assert.Single(catalog.Items).AttachmentName);
            var publicCatalog = await client.GetFromJsonAsync<ProductPage>("/api/marketplace/products");
            Assert.Null(Assert.Single(publicCatalog!.Items, item => item.Id == product.Id).AttachmentName);
            var download = await client.GetAsync($"/api/marketplace/store/products/{product.Id}/attachment");
            Assert.Equal(new byte[] { 1, 2, 3 }, await download.Content.ReadAsByteArrayAsync());
            var stale = await client.PutAsJsonAsync($"/api/marketplace/store/products/{product.Id}",
                new { name = "Changed", priceCents = 100, stock = 2, product.Revision });
            Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        }
        finally
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<WalletDbContext>();
            var storedUser = await db.Users.FindAsync(seller.Id);
            if (storedUser is not null)
            {
                db.Users.Remove(storedUser);
                await db.SaveChangesAsync();
            }
        }
    }

    [Fact]
    public async Task Attachments_are_limited_private_and_reject_stale_revisions()
    {
        await using var factory = new MarketplaceFactory();
        using var client = factory.CreateClient();
        var issuer = factory.Services.GetRequiredService<JwtTokenIssuer>();
        var seller = new ApplicationUser { Id = Guid.NewGuid() };
        Authorize(client, issuer, seller);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/marketplace/store", new { name = "Store" })).StatusCode);
        var created = await client.PostAsJsonAsync("/api/marketplace/store/products", new { name = "Item", priceCents = 100, stock = 1 });
        var product = await created.Content.ReadFromJsonAsync<ProductSummary>();
        Assert.NotNull(product);

        using var upload = Upload([1, 2, 3], "../../example.txt");
        var result = await client.PutAsync($"/api/marketplace/store/products/{product.Id}/attachment?revision={product.Revision}", upload);
        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        var updated = await result.Content.ReadFromJsonAsync<ProductSummary>();
        Assert.NotNull(updated);
        Assert.True(updated.HasAttachment);
        Assert.Equal("example.txt", updated.AttachmentName);
        var sellerInventory = await client.GetFromJsonAsync<ProductPage>("/api/marketplace/store/products");
        Assert.Equal("example.txt", Assert.Single(sellerInventory!.Items).AttachmentName);
        var download = await client.GetAsync($"/api/marketplace/store/products/{product.Id}/attachment");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("application/octet-stream", download.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(new byte[] { 1, 2, 3 }, await download.Content.ReadAsByteArrayAsync());
        Assert.DoesNotContain("..", download.Content.Headers.ContentDisposition?.ToString() ?? "");

        using var stale = Upload([4], "new.txt");
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsync($"/api/marketplace/store/products/{product.Id}/attachment?revision={product.Revision}", stale)).StatusCode);
        using var tooLarge = Upload(new byte[2_000_001], "large.bin");
        var largeResponse = await client.PutAsync($"/api/marketplace/store/products/{product.Id}/attachment?revision={updated.Revision}", tooLarge);
        Assert.True(largeResponse.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge);

        Authorize(client, issuer, new ApplicationUser { Id = Guid.NewGuid() });
        var buyerCatalog = await client.GetFromJsonAsync<ProductPage>("/api/marketplace/products");
        Assert.Null(Assert.Single(buyerCatalog!.Items).AttachmentName);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/marketplace/store/products/{product.Id}/attachment")).StatusCode);
        using var otherUpload = Upload([5], "other.txt");
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsync($"/api/marketplace/store/products/{product.Id}/attachment?revision={updated.Revision}", otherUpload)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/marketplace/store/products/{product.Id}/attachment?revision={updated.Revision}")).StatusCode);

        Authorize(client, issuer, seller);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/marketplace/store/products/{product.Id}/attachment?revision={product.Revision}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.DeleteAsync($"/api/marketplace/store/products/{product.Id}/attachment?revision={updated.Revision}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/marketplace/store/products/{product.Id}/attachment")).StatusCode);
    }

    [Fact]
    public async Task Store_and_inventory_require_mfa_and_only_owner_can_modify()
    {
        await using var factory = new MarketplaceFactory();
        using var client = factory.CreateClient();
        var issuer = factory.Services.GetRequiredService<JwtTokenIssuer>();
        var seller = new ApplicationUser { Id = Guid.NewGuid() };
        var buyer = new ApplicationUser { Id = Guid.NewGuid() };
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/marketplace/products")).StatusCode);
        Authorize(client, issuer, seller, "oauth", true);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/marketplace/products")).StatusCode);
        Authorize(client, issuer, seller);

        var storeResponse = await client.PostAsJsonAsync("/api/marketplace/store", new { name = "Test store", description = "Demo" });
        Assert.Equal(HttpStatusCode.OK, storeResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/marketplace/store", new { name = "Second" })).StatusCode);
        var invalidProducts = new[]
        {
            new { name = " ", description = "", priceCents = 100L, stock = 1 },
            new { name = new string('x', 121), description = "", priceCents = 100L, stock = 1 },
            new { name = "Item", description = new string('x', 4001), priceCents = 100L, stock = 1 },
            new { name = "Item", description = "", priceCents = 0L, stock = 1 },
            new { name = "Item", description = "", priceCents = 1_000_000_000L, stock = 1 },
            new { name = "Item", description = "", priceCents = 100L, stock = -1 },
            new { name = "Item", description = "", priceCents = 100L, stock = 1_000_001 }
        };
        foreach (var invalid in invalidProducts)
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/marketplace/store/products", invalid)).StatusCode);

        var create = await client.PostAsJsonAsync("/api/marketplace/store/products",
            new { name = "Item", description = "Details", priceCents = 1250, stock = 4 });
        Assert.Equal(HttpStatusCode.OK, create.StatusCode);
        var product = await create.Content.ReadFromJsonAsync<ProductSummary>();
        Assert.NotNull(product);
        Assert.Equal("Test store", product.StoreName);

        var update = new { name = "Updated", description = "Details", priceCents = 2000, stock = 3, product.Revision };
        Authorize(client, issuer, buyer);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync($"/api/marketplace/store/products/{product.Id}", update)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/marketplace/store/products/{product.Id}?revision={product.Revision}")).StatusCode);
        var catalog = await client.GetFromJsonAsync<ProductPage>("/api/marketplace/products");
        Assert.NotNull(catalog);
        Assert.Single(catalog.Items);

        Authorize(client, issuer, seller);
        var updatedResponse = await client.PutAsJsonAsync($"/api/marketplace/store/products/{product.Id}", update);
        Assert.Equal(HttpStatusCode.OK, updatedResponse.StatusCode);
        var updated = await updatedResponse.Content.ReadFromJsonAsync<ProductSummary>();
        Assert.NotNull(updated);
        Assert.NotEqual(product.Revision, updated.Revision);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/marketplace/store/products/{product.Id}", update)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/marketplace/store/products/{product.Id}?revision={product.Revision}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/marketplace/store/products/{product.Id}?revision={updated.Revision}")).StatusCode);
    }

    [Fact]
    public async Task Catalog_is_paged_and_rejects_invalid_offsets()
    {
        await using var factory = new MarketplaceFactory();
        using var client = factory.CreateClient();
        var issuer = factory.Services.GetRequiredService<JwtTokenIssuer>();
        var user = new ApplicationUser { Id = Guid.NewGuid() };
        Authorize(client, issuer, user);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WalletDbContext>();
            var store = new MarketplaceStore { OwnerId = user.Id, Name = "Store" };
            db.MarketplaceStores.Add(store);
            for (var index = 0; index < 51; index++)
                db.MarketplaceProducts.Add(new MarketplaceProduct { StoreId = store.Id, Name = $"Item {index}", PriceCents = 100, Stock = 1 });
            await db.SaveChangesAsync();
        }

        var first = await client.GetFromJsonAsync<ProductPage>("/api/marketplace/products");
        var second = await client.GetFromJsonAsync<ProductPage>("/api/marketplace/products?skip=50");
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(50, first.Items.Count);
        Assert.True(first.HasMore);
        Assert.Single(second.Items);
        Assert.False(second.HasMore);
        Assert.Empty(first.Items.Select(item => item.Id).Intersect(second.Items.Select(item => item.Id)));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/marketplace/products?skip=-1")).StatusCode);
    }

    private static void Authorize(HttpClient client, JwtTokenIssuer issuer, ApplicationUser user, string method = "mfa", bool pending = false) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", issuer.Issue(user, method, pending).Token);

    private static MultipartFormDataContent Upload(byte[] bytes, string name)
    {
        var content = new MultipartFormDataContent();
        content.Add(new ByteArrayContent(bytes), "file", name);
        return content;
    }

    private sealed class MarketplaceSqlFactAttribute : FactAttribute
    {
        public MarketplaceSqlFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("QBWALLET_TEST_SQL")))
                Skip = "Set QBWALLET_TEST_SQL to a dedicated migrated test database.";
        }
    }

    private sealed class MarketplaceFactory(string? connectionString = null) : WebApplicationFactory<Program>
    {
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
