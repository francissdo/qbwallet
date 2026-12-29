using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using QBWallet.Infrastructure.Bitcoin;
using QBWallet.Infrastructure.Identity;
using QBWallet.Infrastructure.Persistence;
using QBWallet.WebApi.Security;

namespace QBWallet.Infrastructure.Tests;

public sealed class BitcoinNodeApiTests
{
    [Fact]
    public async Task Migrations_match_runtime_database_model()
    {
        await using var factory = new NodeApiFactory(useSqlServerModel: true);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WalletDbContext>();

        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task Node_status_requires_completed_mfa()
    {
        await using var factory = new NodeApiFactory();
        using var client = factory.CreateClient();
        var issuer = factory.Services.GetRequiredService<JwtTokenIssuer>();
        var user = new ApplicationUser { Id = Guid.NewGuid() };

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/bitcoin/node")).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", issuer.Issue(user, "password", true).Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/bitcoin/node")).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", issuer.Issue(user, "mfa", false).Token);
        var response = await client.GetAsync("/api/bitcoin/node");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("not configured", await response.Content.ReadAsStringAsync());
    }

    private sealed class NodeApiFactory(bool useSqlServerModel = false) : WebApplicationFactory<Program>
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
            builder.ConfigureServices(services =>
            {
                services.UseTestVault();
                services.RemoveAll<RegtestNodeClient>();
                services.AddSingleton(new RegtestNodeClient(false, null, null, null, new HttpClient()));
                if (!useSqlServerModel)
                {
                    // Every signed-in request checks for suspension, so these need a reachable database.
                    services.RemoveAll<DbContextOptions>();
                    services.RemoveAll<DbContextOptions<WalletDbContext>>();
                    services.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<WalletDbContext>>();
                    services.AddDbContext<WalletDbContext>(options => options.UseInMemoryDatabase("node-api"));
                }
            });
        }
    }
}
