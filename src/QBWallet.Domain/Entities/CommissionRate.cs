namespace QBWallet.Domain.Entities;

/// <summary>Platform commission for one feature, editable directly in the database.</summary>
public sealed class CommissionRate
{
    public const string MarketplaceSale = "MarketplaceSale";
    public const string LotteryWinnings = "LotteryWinnings";
    public const int DefaultBasisPoints = 500;

    public string Feature { get; set; } = string.Empty;
    public int RateBasisPoints { get; set; }
    // Smallest unit of the feature: cents for sales, practice credits for lottery prizes.
    public long FlatFee { get; set; }

    public static long Calculate(long amount, int rateBasisPoints, long flatFee)
    {
        var percentage = (amount * Math.Clamp(rateBasisPoints, 0, 10_000) + 5_000) / 10_000;
        return Math.Min(amount, percentage + Math.Clamp(flatFee, 0, amount));
    }
}
