using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using QBWallet.Application.Security;
using QBWallet.Infrastructure.Cryptography;

namespace QBWallet.Infrastructure.Tests;

public sealed class VaultClientSecurityTests
{
    [Theory]
    [InlineData("https://vault.example.test:8200", "Production", false, true)]
    [InlineData("http://127.0.0.1:8200", "Development", true, true)]
    [InlineData("http://[::1]:8200", "Development", true, true)]
    [InlineData("http://127.0.0.1:8200", "Development", false, false)]
    [InlineData("http://127.0.0.1:8200", "Production", true, false)]
    [InlineData("http://vault.example.test:8200", "Development", true, false)]
    [InlineData("http://localhost:8200", "Development", true, false)]
    [InlineData("ftp://127.0.0.1:8200", "Development", true, false)]
    [InlineData("https://user:password@vault.example.test", "Production", false, false)]
    [InlineData("https://vault.example.test/path", "Production", false, true)]
    [InlineData("https://vault.example.test/?token=secret", "Production", false, false)]
    [InlineData("https://vault.example.test/#fragment", "Production", false, false)]
    [InlineData("not-a-url", "Development", true, false)]
    public void Both_vault_providers_enforce_endpoint_policy(
        string address, string environmentName, bool allowLoopback, bool allowed)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Vault:Address"] = address,
            ["Vault:Token"] = "test-token",
            ["Vault:TransitKeyName"] = "test-key",
            ["Vault:AllowInsecureLoopback"] = allowLoopback.ToString()
        }).Build();
        using var host = Host.CreateDefaultBuilder().UseEnvironment(environmentName).Build();
        var environment = host.Services.GetRequiredService<IHostEnvironment>();

        if (allowed)
        {
            _ = new VaultTransitKeyProtector(config, environment);
            _ = new VaultTransitCryptoProvider(config, environment);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => new VaultTransitKeyProtector(config, environment));
            Assert.Throws<InvalidOperationException>(() => new VaultTransitCryptoProvider(config, environment));
        }
    }

    [Fact]
    public void Api_rejects_an_insecure_vault_address_at_startup()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(Environments.Development);
            builder.UseSetting("Authentication:Jwt:SigningKey", "test-only-signing-key-not-for-production-123");
            builder.UseSetting("Authentication:Jwt:Issuer", "test");
            builder.UseSetting("Authentication:Jwt:Audience", "test");
            builder.UseSetting("ConnectionStrings:WalletDb", "Server=localhost;Database=test;Integrated Security=true");
            builder.UseSetting("Vault:Address", "http://remote.example.test:8200");
            builder.UseSetting("Vault:AllowInsecureLoopback", "true");
        });

        Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
    }

    [Fact]
    public async Task Vault_requests_do_not_follow_redirects()
    {
        var source = new TcpListener(IPAddress.Loopback, 0);
        var destination = new TcpListener(IPAddress.Loopback, 0);
        source.Start();
        destination.Start();
        try
        {
            var sourcePort = ((IPEndPoint)source.LocalEndpoint).Port;
            var destinationPort = ((IPEndPoint)destination.LocalEndpoint).Port;
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Vault:Address"] = $"http://127.0.0.1:{sourcePort}",
                ["Vault:Token"] = "test-token",
                ["Vault:TransitKeyName"] = "test-key",
                ["Vault:AllowInsecureLoopback"] = "true"
            }).Build();
            using var host = Host.CreateDefaultBuilder().UseEnvironment(Environments.Development).Build();
            var protector = new VaultTransitKeyProtector(config, host.Services.GetRequiredService<IHostEnvironment>());
            var request = protector.WrapAsync(new byte[] { 1, 2, 3 });
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var connection = await source.AcceptTcpClientAsync(timeout.Token);
            await using var stream = connection.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
            while (!string.IsNullOrEmpty(await reader.ReadLineAsync(timeout.Token))) { }
            var response = Encoding.ASCII.GetBytes(
                $"HTTP/1.1 307 Temporary Redirect\r\nLocation: http://127.0.0.1:{destinationPort}/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
            await stream.WriteAsync(response, timeout.Token);

            var error = await Record.ExceptionAsync(() => request.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.NotNull(error);
            Assert.IsNotType<TimeoutException>(error);
            Assert.False(destination.Pending());
        }
        finally
        {
            source.Stop();
            destination.Stop();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Allowed_loopback_vault_requests_still_work(bool useKeyProtector)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Vault:Address"] = $"http://127.0.0.1:{port}",
                ["Vault:Token"] = "test-token",
                ["Vault:TransitKeyName"] = "test-key",
                ["Vault:AllowInsecureLoopback"] = "true"
            }).Build();
            using var host = Host.CreateDefaultBuilder().UseEnvironment(Environments.Development).Build();
            var environment = host.Services.GetRequiredService<IHostEnvironment>();
            Task<string>? wrapped = null;
            Task<CryptoEnvelope>? encrypted = null;
            if (useKeyProtector)
                wrapped = new VaultTransitKeyProtector(config, environment).WrapAsync(new byte[] { 1, 2, 3 });
            else
                encrypted = new VaultTransitCryptoProvider(config, environment).EncryptAsync(new byte[] { 1, 2, 3 }, Guid.NewGuid(), 1);

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var connection = await listener.AcceptTcpClientAsync(timeout.Token);
            await using var stream = connection.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);
            while (!string.IsNullOrEmpty(await reader.ReadLineAsync(timeout.Token))) { }
            const string body = "{\"data\":{\"ciphertext\":\"vault:v1:test\"}}";
            var response = Encoding.ASCII.GetBytes(
                $"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}");
            await stream.WriteAsync(response, timeout.Token);

            if (wrapped is not null)
                Assert.Equal("vault:v1:test", await wrapped.WaitAsync(TimeSpan.FromSeconds(5)));
            else
                Assert.Equal("vault:v1:test", Encoding.UTF8.GetString((await encrypted!.WaitAsync(TimeSpan.FromSeconds(5))).Ciphertext));
        }
        finally
        {
            listener.Stop();
        }
    }
}
