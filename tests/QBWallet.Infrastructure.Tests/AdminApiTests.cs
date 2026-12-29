using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using QBWallet.Domain.Entities;
using QBWallet.Infrastructure.Identity;
using QBWallet.Infrastructure.Persistence;
using QBWallet.WebApi.Controllers;
using QBWallet.WebApi.Logging;
using QBWallet.WebApi.Security;

namespace QBWallet.Infrastructure.Tests;

public sealed class AdminApiTests
{
    private const string Reason = "Support ticket 1";

    [Fact]
    public async Task Only_current_administrators_reach_the_admin_api()
    {
        await using var factory = new AdminFactory();
        var admin = await factory.AddUserAsync("admin@example.test");
        var other = await factory.AddUserAsync("user@example.test");
        using var client = factory.ClientFor(admin);
        using var otherClient = factory.ClientFor(other);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/overview")).StatusCode);
        Assert.Equal(0, await factory.GrantAsync("ADMIN@example.test"));
        Assert.Equal(1, await factory.GrantAsync("nobody@example.test"));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/admin/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await otherClient.GetAsync("/api/admin/users")).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await ActAsync(client, admin, "revoke-admin")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ActAsync(client, other, "grant-admin")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ActAsync(otherClient, admin, "revoke-admin")).StatusCode);
        // The same token stops working as soon as the role is removed.
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/overview")).StatusCode);
    }

    [Fact]
    public async Task Account_corrections_are_validated_audited_and_take_effect_at_once()
    {
        await using var factory = new AdminFactory();
        var admin = await factory.AddUserAsync("admin@example.test");
        var id = await factory.AddUserAsync("user@example.test");
        await factory.GrantAsync("admin@example.test");
        await factory.UpdateAsync(async db =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == id);
            user.TwoFactorEnabled = true;
            db.UserTokens.Add(new IdentityUserToken<Guid> { UserId = id, LoginProvider = "[AspNetUserStore]", Name = "AuthenticatorKey", Value = "secret" });
        });
        using var client = factory.ClientFor(admin);
        using var user = factory.ClientFor(id);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/admin/users/{id}/actions", new { action = "suspend", reason = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/admin/users/{id}/profile",
            new { userName = "renamed", email = "Admin@example.test", reason = Reason })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/admin/users/{id}/profile",
            new { userName = "renamed", email = "new@example.test", phoneNumber = "555", reason = Reason })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ActAsync(client, id, "reset-mfa")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/admin/users/{id}/credits", new { delta = -5000, reason = Reason })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/admin/users/{id}/credits", new { delta = 250, reason = Reason })).StatusCode);

        var response = await client.GetAsync($"/api/admin/users/{id}");
        Assert.DoesNotContain("secret", await response.Content.ReadAsStringAsync());
        var detail = (await response.Content.ReadFromJsonAsync<AdminUserDetail>())!;
        Assert.Equal(("renamed", "new@example.test", false, 1_250L), (detail.UserName, detail.Email, detail.MfaEnabled, detail.PracticeCredits));
        await factory.UpdateAsync(async db => Assert.Empty(await db.UserTokens.ToListAsync()));

        Assert.Equal(HttpStatusCode.OK, (await user.GetAsync("/api/lottery")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ActAsync(client, id, "suspend")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/lottery")).StatusCode);
        await factory.UpdateAsync(async db => Assert.Equal(
            ["grant-admin", "update-profile", "reset-mfa", "adjust-credits", "suspend"],
            await db.AdminAuditEntries.OrderBy(entry => entry.Id).Select(entry => entry.Action).ToListAsync()));
    }

    [Fact]
    public async Task Settings_change_app_behaviour_and_corrections_keep_money_consistent()
    {
        await using var factory = new AdminFactory();
        var admin = await factory.AddUserAsync("admin@example.test");
        var player = await factory.AddUserAsync("player@example.test");
        await factory.GrantAsync("admin@example.test");
        using var client = factory.ClientFor(admin);
        using var playerClient = factory.ClientFor(player);
        using var anonymous = factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        var create = new { title = "Pool", ticketPrice = 10, ticketCount = 4, maxTicketsPerUser = 4, prizePercents = new[] { 100 }, disclaimerVersion = LotteryController.DisclaimerVersion };
        var lottery = (await (await playerClient.PostAsJsonAsync("/api/lottery", create)).Content.ReadFromJsonAsync<LotterySummary>())!;
        await playerClient.PostAsJsonAsync($"/api/lottery/{lottery.Id}/tickets",
            new { requestId = Guid.NewGuid(), quantity = 3, disclaimerVersion = LotteryController.DisclaimerVersion });

        var change = new { appName = "Acme", theme = "light", accentColor = "#112233", announcement = "Hello", marketplaceEnabled = true,
            lotteryEnabled = false, registrationOpen = false, revision = Guid.Empty, reason = Reason };
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/admin/settings/app", change with { accentColor = "red;}" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/admin/settings/app", change)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync("/api/admin/settings/app", change)).StatusCode);
        var shown = (await anonymous.GetFromJsonAsync<PublicAppSettings>("/api/app-settings"))!;
        Assert.Equal(("Acme", "light", false), (shown.AppName, shown.Theme, shown.LotteryEnabled));
        Assert.Equal(HttpStatusCode.Conflict, (await playerClient.PostAsJsonAsync("/api/lottery", create)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/admin/settings/commissions/MarketplaceSale",
            new { rateBasisPoints = 250, flatFee = 5, reason = Reason })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/admin/settings/commissions/MarketplaceSale",
            new { rateBasisPoints = 10_001, flatFee = 0, reason = Reason })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/admin/lotteries/{lottery.Id}/cancel", new { reason = Reason })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/admin/lotteries/{lottery.Id}/cancel", new { reason = Reason })).StatusCode);
        await factory.UpdateAsync(async db =>
        {
            Assert.Equal(1_000, (await db.PracticeAccounts.SingleAsync(item => item.UserId == player)).Balance);
            Assert.Equal(250, (await db.CommissionRates.SingleAsync(rate => rate.Feature == CommissionRate.MarketplaceSale)).RateBasisPoints);
        });

        var product = new MarketplaceProduct { Name = "Item", PriceCents = 100, Stock = 1, Store = new MarketplaceStore { OwnerId = admin, Name = "Shop" } };
        var order = new MarketplaceOrder { BuyerId = player, SellerId = admin, StoreName = "Shop" };
        order.Lines.Add(new MarketplaceOrderLine { ProductId = product.Id, ProductName = "Item", Quantity = 2, UnitPriceCents = 100 });
        await factory.UpdateAsync(db => { db.AddRange(product, order); return Task.CompletedTask; });
        Task<HttpResponseMessage> Set(string status) => client.PostAsJsonAsync($"/api/admin/orders/{order.Id}/status", new { status, reason = Reason });

        Assert.Equal(HttpStatusCode.OK, (await Set("Fulfilled")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Set("Cancelled")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Set("Placed")).StatusCode);
        await factory.UpdateAsync(async db => Assert.Equal(3, (await db.MarketplaceProducts.SingleAsync()).Stock));
    }

    [Fact]
    public async Task The_application_is_offline_while_vault_is_unavailable()
    {
        await using var factory = new AdminFactory();
        var id = await factory.AddUserAsync("user@example.test");
        using var client = factory.ClientFor(id);
        var vault = factory.Services.GetRequiredService<TestSettingsVault>();
        var monitor = factory.Services.GetServices<IHostedService>().OfType<VaultMonitor>().Single();

        vault.Fails = true;
        await monitor.CheckAsync(default);
        await monitor.CheckAsync(default);
        var offline = await client.GetAsync("/api/lottery");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, offline.StatusCode);
        Assert.Contains("offline", await offline.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("/health/ready")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);

        vault.Fails = false;
        await monitor.CheckAsync(default);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/lottery")).StatusCode);
    }

    [Fact]
    public async Task Log_settings_are_saved_to_vault_without_exposing_the_mail_password()
    {
        await using var factory = new AdminFactory();
        var id = await factory.AddUserAsync("admin@example.test");
        await factory.GrantAsync("admin@example.test");
        using var client = factory.ClientFor(id);
        var vault = factory.Services.GetRequiredService<TestSettingsVault>();
        var settings = new LogSettings
        {
            Smtp = new SmtpSettings { Host = "smtp.example.test", From = "alerts@example.test", Username = "mailer" }
        };
        Task<HttpResponseMessage> SaveAsync(LogSettings changed, string? password, int version) =>
            client.PutAsJsonAsync("/api/admin/logs/settings", new { settings = changed, password, version, reason = Reason });

        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(settings, "s3cret-mail", 0)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SaveAsync(settings, null, 0)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(settings with { RetentionDays = 7 }, null, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await SaveAsync(settings with { Smtp = settings.Smtp with { Host = "other.example.test" } }, null, 2)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(settings with { MinimumLevel = "None" }, null, 2)).StatusCode);
        Assert.Equal(("s3cret-mail", 7), (vault.Stored.Settings.Smtp.Password, vault.Stored.Settings.RetentionDays));

        Assert.DoesNotContain("s3cret-mail", await client.GetStringAsync("/api/admin/logs/settings"));
        await factory.UpdateAsync(async db => Assert.DoesNotContain(
            await db.AdminAuditEntries.ToListAsync(), entry => entry.Details.Contains("s3cret-mail")));

        // The saves above are events too, and reach the database through the background writer.
        var entries = string.Empty;
        for (var attempt = 0; attempt < 50 && !entries.Contains("/api/admin/logs/settings returned 200"); attempt++)
        {
            await Task.Delay(100);
            entries = await client.GetStringAsync("/api/admin/logs?level=Information");
        }
        Assert.Contains("/api/admin/logs/settings returned 200", entries);
        Assert.DoesNotContain("s3cret-mail", entries);
    }

    private static Task<HttpResponseMessage> ActAsync(HttpClient client, Guid id, string action) =>
        client.PostAsJsonAsync($"/api/admin/users/{id}/actions", new { action, reason = Reason });

    private sealed class AdminFactory : WebApplicationFactory<Program>
    {
        private readonly string _databaseName = $"qbwallet-{Guid.NewGuid():N}";

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("Authentication:Jwt:SigningKey", new string('k', 48));
            builder.UseSetting("Authentication:Jwt:Issuer", "QBWallet.Tests");
            builder.UseSetting("Authentication:Jwt:Audience", "QBWallet.Tests");
            builder.UseSetting("Authentication:Google:ClientId", "test-google-client");
            builder.UseSetting("Authentication:Google:ClientSecret", "test-google-secret");
            builder.UseSetting("Authentication:Facebook:AppId", "test-facebook-client");
            builder.UseSetting("Authentication:Facebook:AppSecret", "test-facebook-secret");
            builder.UseSetting("ConnectionStrings:WalletDb", "Server=localhost;Database=unused");
            builder.ConfigureServices(services =>
            {
                services.UseTestVault();
                services.RemoveAll<DbContextOptions>();
                services.RemoveAll<DbContextOptions<WalletDbContext>>();
                services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<WalletDbContext>>();
                services.AddDbContext<WalletDbContext>(options => options.UseInMemoryDatabase(_databaseName));
            });
        }

        public async Task<Guid> AddUserAsync(string email)
        {
            var user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = email,
                NormalizedUserName = email.ToUpperInvariant(),
                Email = email,
                NormalizedEmail = email.ToUpperInvariant()
            };
            await UpdateAsync(async db =>
            {
                await db.Database.EnsureCreatedAsync();
                db.Users.Add(user);
            });
            return user.Id;
        }

        public async Task<int> GrantAsync(string email)
        {
            await using var scope = Services.CreateAsyncScope();
            return await AdminBootstrap.GrantAsync(scope.ServiceProvider.GetRequiredService<WalletDbContext>(), email, TextWriter.Null);
        }

        public async Task UpdateAsync(Func<WalletDbContext, Task> change)
        {
            await using var scope = Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<WalletDbContext>();
            await change(db);
            await db.SaveChangesAsync();
        }

        public HttpClient ClientFor(Guid userId)
        {
            var client = CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
            using var scope = Services.CreateScope();
            var token = scope.ServiceProvider.GetRequiredService<JwtTokenIssuer>()
                .Issue(new ApplicationUser { Id = userId }, "mfa", false).Token;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return client;
        }
    }
}
