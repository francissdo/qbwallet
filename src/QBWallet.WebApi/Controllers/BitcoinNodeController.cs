using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NBitcoin.RPC;
using QBWallet.Infrastructure.Bitcoin;

namespace QBWallet.WebApi.Controllers;

[ApiController]
[Route("api/bitcoin/node")]
[Authorize(Policy = "MfaCompleted")]
public sealed class BitcoinNodeController(RegtestNodeClient node, ILogger<BitcoinNodeController> logger) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetStatus(CancellationToken cancellationToken)
    {
        try
        {
            var status = await node.GetStatusAsync(cancellationToken);
            return status is null
                ? StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Bitcoin regtest is not configured." })
                : Ok(new { network = "regtest", status.Blocks, status.Headers, status.BestBlockHash });
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Bitcoin regtest RPC request timed out.");
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Bitcoin regtest node timed out." });
        }
        catch (Exception exception) when (exception is HttpRequestException or RPCException or InvalidOperationException)
        {
            logger.LogWarning("Bitcoin regtest RPC request failed: {ErrorType}.", exception.GetType().Name);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Bitcoin regtest node is unavailable or on the wrong network." });
        }
    }
}
