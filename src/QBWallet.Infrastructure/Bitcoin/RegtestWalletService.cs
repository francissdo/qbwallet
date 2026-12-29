using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NBitcoin;
using QBWallet.Application.Security;
using QBWallet.Domain.Entities;
using QBWallet.Infrastructure.Persistence;

namespace QBWallet.Infrastructure.Bitcoin;

public sealed class RegtestWalletService(
    WalletDbContext dbContext,
    ICryptoProviderFactory providers,
    RegtestNodeClient node)
{
    public async Task<(CryptoWallet Wallet, string RecoveryPhrase)> CreateAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        await RequireRegtestAsync(cancellationToken);
        var mnemonic = new Mnemonic(Wordlist.English, WordCount.TwentyFour);
        var wallet = await SaveAsync(userId, mnemonic, cancellationToken);
        return (wallet, mnemonic.ToString());
    }

    public async Task<CryptoWallet> RecoverAsync(
        Guid userId,
        string? recoveryPhrase,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(recoveryPhrase) || recoveryPhrase.Length > 512
            || recoveryPhrase.Any(character => (character < 'a' || character > 'z') && !char.IsWhiteSpace(character)))
            throw new InvalidRecoveryPhraseException();

        Mnemonic mnemonic;
        try
        {
            mnemonic = new Mnemonic(recoveryPhrase, Wordlist.English);
        }
        catch (FormatException)
        {
            throw new InvalidRecoveryPhraseException();
        }

        if (!mnemonic.IsValidChecksum)
            throw new InvalidRecoveryPhraseException();

        await RequireRegtestAsync(cancellationToken);
        return await SaveAsync(userId, mnemonic, cancellationToken);
    }

    private async Task RequireRegtestAsync(CancellationToken cancellationToken)
    {
        if (await node.GetStatusAsync(cancellationToken) is null)
            throw new RegtestNodeUnavailableException("Bitcoin regtest is not configured.");
    }

    private async Task<CryptoWallet> SaveAsync(Guid userId, Mnemonic mnemonic, CancellationToken cancellationToken)
    {
        var publicAddress = mnemonic.DeriveExtKey()
            .Derive(new KeyPath("84'/1'/0'/0/0"))
            .PrivateKey.PubKey.GetAddress(ScriptPubKeyType.Segwit, Network.RegTest)
            .ToString();

        if (await dbContext.CryptoWallets.AnyAsync(
                wallet => wallet.UserId == userId && wallet.Network == "bitcoin-regtest" && wallet.PublicAddress == publicAddress,
                cancellationToken))
            throw new RegtestWalletExistsException();

        var wallet = new CryptoWallet { UserId = userId, Network = "bitcoin-regtest", PublicAddress = publicAddress };
        var plaintext = Encoding.UTF8.GetBytes(mnemonic.ToString());
        try
        {
            var envelope = await providers.GetRequired("AES-256-GCM")
                .EncryptAsync(plaintext, wallet.Id, 1, cancellationToken);
            wallet.EncryptedSeed = envelope.Ciphertext;
            wallet.Nonce = envelope.Nonce;
            wallet.AuthenticationTag = envelope.AuthenticationTag;
            wallet.WrappedDataKey = envelope.WrappedDataKey;
            wallet.AlgorithmId = envelope.AlgorithmId;
            wallet.KeyVersion = envelope.KeyVersion;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }

        dbContext.CryptoWallets.Add(wallet);
        await dbContext.SaveChangesAsync(cancellationToken);
        return wallet;
    }
}

public sealed class InvalidRecoveryPhraseException : Exception;
public sealed class RegtestWalletExistsException : Exception;
