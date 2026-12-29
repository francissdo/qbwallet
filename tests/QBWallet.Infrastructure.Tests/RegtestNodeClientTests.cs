using System.Net;
using System.Text;
using QBWallet.Infrastructure.Bitcoin;

namespace QBWallet.Infrastructure.Tests;

public sealed class RegtestNodeClientTests
{
    [Fact]
    public async Task Disabled_node_does_not_make_an_rpc_request()
    {
        using var http = new HttpClient(new StubHandler(_ => throw new InvalidOperationException("Unexpected request.")));
        var client = new RegtestNodeClient(false, null, null, null, http);

        Assert.Null(await client.GetStatusAsync());
    }

    [Theory]
    [InlineData("http://example.com:18443/")]
    [InlineData("https://127.0.0.1:18443/")]
    [InlineData("http://user:pass@127.0.0.1:18443/")]
    [InlineData("http://127.0.0.1:18443/wallet/test")]
    public void Rejects_unsafe_rpc_urls(string address)
    {
        using var http = new HttpClient();
        Assert.Throws<InvalidOperationException>(() => new RegtestNodeClient(true, address, "user", "password", http));
    }

    [Fact]
    public void Rejects_missing_credentials()
    {
        using var http = new HttpClient();
        Assert.Throws<InvalidOperationException>(() => new RegtestNodeClient(true, "http://127.0.0.1:18443/", "user", "", http));
    }

    [Theory]
    [InlineData("http://127.0.0.1:18443/")]
    [InlineData("http://[::1]:18443/")]
    public void Accepts_loopback_addresses(string address)
    {
        using var http = new HttpClient();
        _ = new RegtestNodeClient(true, address, "user", "password", http);
    }

    [Fact]
    public async Task Reads_regtest_status_using_bitcoin_rpc()
    {
        using var http = new HttpClient(new StubHandler(request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("Basic", request.Headers.Authorization?.Scheme);
            Assert.Contains("getblockchaininfo", request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            return Response("regtest");
        }));
        var client = new RegtestNodeClient(true, "http://127.0.0.1:18443/", "user", "password", http);

        var status = await client.GetStatusAsync();

        Assert.NotNull(status);
        Assert.Equal(42UL, status.Blocks);
        Assert.Equal(43UL, status.Headers);
        Assert.Equal(new string('0', 64), status.BestBlockHash);
    }

    [Theory]
    [InlineData("main")]
    [InlineData("test")]
    public async Task Rejects_nodes_on_other_networks(string chain)
    {
        using var http = new HttpClient(new StubHandler(_ => Response(chain)));
        var client = new RegtestNodeClient(true, "http://127.0.0.1:18443/", "user", "password", http);

        await Assert.ThrowsAsync<RegtestNodeUnavailableException>(() => client.GetStatusAsync());
    }

    [Fact]
    public async Task Surfaces_rpc_connection_errors()
    {
        using var http = new HttpClient(new StubHandler(_ => throw new HttpRequestException("Connection failed.")));
        var client = new RegtestNodeClient(true, "http://127.0.0.1:18443/", "user", "password", http);

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetStatusAsync());
    }

    [Fact]
    public async Task Honors_cancellation()
    {
        using var http = new HttpClient(new StubHandler(_ => throw new InvalidOperationException("Unexpected request.")));
        var client = new RegtestNodeClient(true, "http://127.0.0.1:18443/", "user", "password", http);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetStatusAsync(cancellation.Token));
    }

    private static HttpResponseMessage Response(string chain) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(
            $$"""{"result":{"chain":"{{chain}}","blocks":42,"headers":43,"bestblockhash":"{{new string('0', 64)}}","difficulty":1,"mediantime":1,"verificationprogress":1,"initialblockdownload":false,"chainwork":"{{new string('0', 64)}}","pruned":false},"error":null,"id":1}""",
            Encoding.UTF8,
            "application/json")
    };

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(respond(request));
        }
    }
}
