using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace QBWallet.Domain.Entities;

/// <summary>
/// Commit-reveal drawing. The seed hash is published before tickets are sold and the seed afterwards,
/// so anyone can recompute the winners. The browser verifier in LotteryPage.tsx must match this.
/// </summary>
public static class LotteryDraw
{
    public static string NewSeed() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    public static string Hash(string seed) => Convert.ToHexStringLower(SHA256.HashData(Convert.FromHexString(seed)));

    /// <summary>Returns distinct winning ticket numbers, first place first.</summary>
    public static int[] Winners(string seed, Guid lotteryId, int ticketCount, int places)
    {
        var key = Convert.FromHexString(seed);
        var remaining = Enumerable.Range(1, ticketCount).ToList();
        var winners = new int[places];
        for (var place = 0; place < places; place++)
        {
            // Rejection sampling keeps every remaining ticket equally likely.
            var limit = (1UL << 32) - (1UL << 32) % (ulong)remaining.Count;
            uint value;
            var counter = 0;
            do
            {
                var digest = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes($"{lotteryId:D}:{place}:{counter++}"));
                value = BinaryPrimitives.ReadUInt32BigEndian(digest);
            } while (value >= limit);
            var index = (int)(value % (uint)remaining.Count);
            winners[place] = remaining[index];
            remaining.RemoveAt(index);
        }
        return winners;
    }

    /// <summary>Splits the pool by percentage; rounding leftovers go to first place.</summary>
    public static long[] Prizes(long pool, IReadOnlyList<int> percents)
    {
        var prizes = percents.Select(percent => pool * percent / 100).ToArray();
        prizes[0] += pool - prizes.Sum();
        return prizes;
    }
}
