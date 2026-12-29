using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QBWallet.Application.Security;
using QBWallet.Infrastructure.Cryptography;
using QBWallet.Infrastructure.Persistence;

namespace QBWallet.WebApi.Controllers;

[ApiController]
[Route("api/wallet")]
[Authorize(Policy = "MfaCompleted")]
public sealed class WalletsController(
    WalletDbContext dbContext,
    WalletKeyRotationService keyRotationService,
    ICryptoProviderFactory cryptoProviders) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetWallets(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var userId))
            return Unauthorized();

        var wallets = await dbContext.CryptoWallets
            .AsNoTracking()
            .Where(wallet => wallet.UserId == userId)
            .Select(wallet => new WalletSummary(
                wallet.Id,
                wallet.PublicAddress,
                wallet.Network,
                wallet.AlgorithmId,
                wallet.KeyVersion,
                wallet.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return Ok(wallets);
    }

    [HttpGet("{walletId:guid}/transactions")]
    public async Task<IActionResult> GetTransactions(Guid walletId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var userId))
            return Unauthorized();

        var ownsWallet = await dbContext.CryptoWallets
            .AnyAsync(wallet => wallet.Id == walletId && wallet.UserId == userId, cancellationToken);
        if (!ownsWallet)
            return NotFound();

        var transactions = await dbContext.TransactionRecords
            .AsNoTracking()
            .Where(record => record.CryptoWalletId == walletId)
            .OrderByDescending(record => record.CreatedAtUtc)
            .Select(record => new TransactionSummary(
                record.TransactionId,
                record.Direction,
                record.AmountSatoshis,
                record.Status,
                record.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return Ok(transactions);
    }

    [HttpPost("{walletId:guid}/security/encryption")]
    public async Task<IActionResult> RotateEncryption(
        Guid walletId,
        [FromBody] RotateEncryptionRequest request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out var userId))
            return Unauthorized();
        if (string.IsNullOrWhiteSpace(request.TargetAlgorithmId) || request.TargetAlgorithmId.Length > 64)
            return BadRequest(new { error = "A supported target algorithm is required." });
        try
        {
            _ = cryptoProviders.GetRequired(request.TargetAlgorithmId);
        }
        catch (NotSupportedException)
        {
            return BadRequest(new { error = "The requested encryption algorithm is not supported." });
        }

        try
        {
            var result = await keyRotationService.RotateAsync(
                userId,
                walletId,
                request.TargetAlgorithmId,
                cancellationToken);
            return result is null
                ? NotFound()
                : Ok(new { algorithmId = result.Value.AlgorithmId, keyVersion = result.Value.KeyVersion });
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new { error = "The wallet changed during the encryption upgrade. Retry with current data." });
        }
    }
}

public sealed record WalletSummary(
    Guid Id,
    string PublicAddress,
    string Network,
    string AlgorithmId,
    int KeyVersion,
    DateTimeOffset CreatedAtUtc);

public sealed record TransactionSummary(
    string TransactionId,
    string Direction,
    long AmountSatoshis,
    string Status,
    DateTimeOffset CreatedAtUtc);

public sealed record RotateEncryptionRequest(string TargetAlgorithmId);
