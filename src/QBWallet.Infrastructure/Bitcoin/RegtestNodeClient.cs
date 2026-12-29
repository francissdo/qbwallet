using System.Net;
using NBitcoin;
using NBitcoin.RPC;

namespace QBWallet.Infrastructure.Bitcoin;

public sealed class RegtestNodeClient
{
    private readonly RPCClient? rpc;

    public RegtestNodeClient(bool enabled, string? address, string? username, string? password, HttpClient httpClient)
    {
        if (!enabled)
            return;

        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttp
            || !IPAddress.TryParse(uri.Host, out var ip)
            || !IPAddress.IsLoopback(ip)
            || uri.AbsolutePath != "/"
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
            throw new InvalidOperationException("Bitcoin regtest RPC must use a loopback IP address and an HTTP root URL.");

        if (string.IsNullOrWhiteSpace(username) || username.Contains(':') || string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("Bitcoin regtest RPC credentials are required.");

        var credentials = new RPCCredentialString { UserPassword = new NetworkCredential(username, password) };
        rpc = new RPCClient(credentials, uri, Network.RegTest) { HttpClient = httpClient };
    }

    public async Task<RegtestNodeStatus?> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        if (rpc is null)
            return null;

        var info = await rpc.GetBlockchainInfoAsync(cancellationToken);
        if (info.Chain != Network.RegTest)
            throw new RegtestNodeUnavailableException("The configured Bitcoin node is not on regtest.");

        return new RegtestNodeStatus(info.Blocks, info.Headers, info.BestBlockHash.ToString());
    }
}

public sealed record RegtestNodeStatus(ulong Blocks, ulong Headers, string BestBlockHash);

public sealed class RegtestNodeUnavailableException(string message) : InvalidOperationException(message);
