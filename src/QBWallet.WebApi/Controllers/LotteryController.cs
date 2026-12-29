using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QBWallet.Domain.Entities;
using QBWallet.Infrastructure.Persistence;
using QBWallet.WebApi.Security;

namespace QBWallet.WebApi.Controllers;

/// <summary>
/// Player-pooled lottery on practice credits. The platform never buys tickets or funds prizes;
/// it runs the draw and takes a commission from each prize.
/// </summary>
[ApiController]
[Route("api/lottery")]
[Authorize(Policy = "MfaCompleted")]
public sealed class LotteryController(WalletDbContext db) : ControllerBase
{
    public const string DisclaimerVersion = "2026-12-29";
    private const int MinTickets = 2;
    private const int MaxTickets = 1_000;
    private const int MaxPlaces = 10;
    private const int MaxOpenPerCreator = 5;

    private static readonly string[] Disclaimer =
    [
        "Test environment only. Lotteries use practice credits that cannot be bought, sold, withdrawn or exchanged for money or cryptocurrency.",
        "Players fund the whole prize pool. The platform does not buy tickets, add to the pool or keep any of it apart from the commission shown.",
        "The commission shown on each lottery is deducted from every prize before it is credited.",
        "A lottery draws automatically when its last ticket is sold. Every ticket has an equal chance, and most tickets win nothing.",
        "The creator may cancel a lottery before it fills, and ticket holders may cancel one that has expired. All tickets are then refunded in full.",
        "A seed hash is published before sales and the seed after the draw so results can be checked. This does not protect against an operator with database access.",
        "You must be 18 or older. Real-money lotteries are illegal for private operators in many places. Nothing here offers one.",
        "If gambling is causing you harm, stop and contact a local problem gambling helpline."
    ];

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        var settings = await SettingsAsync(cancellationToken);
        var rate = await RateAsync(cancellationToken);
        var account = await db.PracticeAccounts.AsNoTracking().SingleOrDefaultAsync(item => item.UserId == userId, cancellationToken);
        var query = db.Lotteries.AsNoTracking().Include(lottery => lottery.Tickets);
        var open = await query.Where(lottery => lottery.Status == LotteryStatus.Open)
            .OrderByDescending(lottery => lottery.CreatedAtUtc).Take(50).ToListAsync(cancellationToken);
        var closed = await query.Where(lottery => lottery.Status != LotteryStatus.Open
                && (lottery.CreatorId == userId || lottery.Tickets.Any(ticket => ticket.BuyerId == userId)))
            .OrderByDescending(lottery => lottery.ClosedAtUtc).Take(20).ToListAsync(cancellationToken);
        return Ok(new LotteryLobby(
            account?.Balance ?? settings.StartingCredits,
            settings.MaxPool,
            rate.RateBasisPoints,
            rate.FlatFee,
            DisclaimerVersion,
            Disclaimer,
            open.Concat(closed).Select(lottery => Summarize(lottery, userId, settings)).ToArray()));
    }

    [HttpPost]
    [EnableRateLimiting("lottery")]
    public async Task<IActionResult> Create([FromBody] CreateLotteryRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        if (request.DisclaimerVersion != DisclaimerVersion)
            return BadRequest(new { error = "Accept the current lottery disclaimer first." });
        if (!(await db.CurrentAppSettingsAsync(cancellationToken)).LotteryEnabled)
            return Conflict(new { error = "The lottery is turned off." });
        var settings = await SettingsAsync(cancellationToken);
        var title = request.Title?.Trim() ?? string.Empty;
        var percents = request.PrizePercents;
        if (title.Length is 0 or > 80)
            return BadRequest(new { error = "Enter a title of up to 80 characters." });
        if (request.TicketCount is < MinTickets or > MaxTickets || request.TicketPrice < 1
            || request.TicketPrice > settings.MaxPool / request.TicketCount)
            return BadRequest(new { error = $"Use {MinTickets} to {MaxTickets} tickets and a total pool of at most {settings.MaxPool} credits." });
        if (request.MaxTicketsPerUser < 1 || request.MaxTicketsPerUser > request.TicketCount)
            return BadRequest(new { error = "The per-player limit must be between 1 and the number of tickets." });
        if (percents is null || percents.Count is 0 or > MaxPlaces || percents.Count > request.TicketCount
            || percents.Any(percent => percent is < 1 or > 100) || percents.Sum() != 100
            || percents.Any(percent => request.TicketPrice * request.TicketCount * percent < 100))
            return BadRequest(new { error = $"Provide 1 to {MaxPlaces} prizes, no more than the ticket count, each worth at least 1 credit and totalling 100%." });
        if (await db.Lotteries.CountAsync(item => item.CreatorId == userId && item.Status == LotteryStatus.Open, cancellationToken) >= MaxOpenPerCreator)
            return Conflict(new { error = $"You can have at most {MaxOpenPerCreator} open lotteries." });

        var rate = await RateAsync(cancellationToken);
        var seed = LotteryDraw.NewSeed();
        var lottery = new Lottery
        {
            CreatorId = userId,
            Title = title,
            TicketPrice = request.TicketPrice,
            TicketCount = request.TicketCount,
            MaxTicketsPerUser = request.MaxTicketsPerUser,
            PrizePercents = [.. percents],
            CommissionBasisPoints = rate.RateBasisPoints,
            CommissionFlatFee = rate.FlatFee,
            Seed = seed,
            SeedHash = LotteryDraw.Hash(seed)
        };
        db.Lotteries.Add(lottery);
        await db.SaveChangesAsync(cancellationToken);
        return Ok(Summarize(lottery, userId, settings));
    }

    [HttpPost("{id:guid}/tickets")]
    [EnableRateLimiting("lottery")]
    public async Task<IActionResult> Buy(Guid id, [FromBody] BuyTicketsRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        if (request.DisclaimerVersion != DisclaimerVersion)
            return BadRequest(new { error = "Accept the current lottery disclaimer first." });
        if (request.RequestId == Guid.Empty || request.Quantity is < 1 or > MaxTickets)
            return BadRequest(new { error = "Provide a request ID and a positive number of tickets." });
        var lottery = await LoadAsync(id, cancellationToken);
        if (lottery is null)
            return NotFound();
        var settings = await SettingsAsync(cancellationToken);

        // A retried request must not buy twice.
        if (lottery.Tickets.Any(ticket => ticket.BuyerId == userId && ticket.RequestId == request.RequestId))
            return Ok(Summarize(lottery, userId, settings));
        if (!(await db.CurrentAppSettingsAsync(cancellationToken)).LotteryEnabled)
            return Conflict(new { error = "The lottery is turned off." });
        if (lottery.Status != LotteryStatus.Open)
            return Conflict(new { error = "This lottery is closed." });
        if (request.Quantity > lottery.TicketCount - lottery.TicketsSold)
            return Conflict(new { error = "Not enough tickets remain." });
        if (lottery.Tickets.Count(ticket => ticket.BuyerId == userId) + request.Quantity > lottery.MaxTicketsPerUser)
            return Conflict(new { error = $"The limit is {lottery.MaxTicketsPerUser} tickets per player." });

        var account = await AccountAsync(userId, settings, cancellationToken);
        var cost = lottery.TicketPrice * request.Quantity;
        if (account.Balance < cost)
            return Conflict(new { error = "Not enough practice credits." });
        account.Balance -= cost;
        account.Revision = Guid.NewGuid();

        var now = DateTimeOffset.UtcNow;
        for (var index = 0; index < request.Quantity; index++)
        {
            var ticket = new LotteryTicket
            {
                LotteryId = lottery.Id,
                Number = ++lottery.TicketsSold,
                BuyerId = userId,
                RequestId = request.RequestId,
                DisclaimerVersion = request.DisclaimerVersion,
                PurchasedAtUtc = now
            };
            lottery.Tickets.Add(ticket);
            db.LotteryTickets.Add(ticket);
        }
        lottery.Revision = Guid.NewGuid();
        // Drawing in the same save means a full pool can never be left undrawn or half paid.
        if (lottery.TicketsSold == lottery.TicketCount)
            await DrawAsync(lottery, settings, now, cancellationToken);

        return await SaveAsync(lottery, userId, settings, cancellationToken);
    }

    [HttpPost("{id:guid}/cancel")]
    [EnableRateLimiting("lottery")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        var lottery = await LoadAsync(id, cancellationToken);
        if (lottery is null)
            return NotFound();
        var settings = await SettingsAsync(cancellationToken);
        if (!CanCancel(lottery, userId, settings))
            return Conflict(new { error = "Only the creator, or a ticket holder after expiry, can cancel an open lottery." });

        await RefundAndCancelAsync(db, lottery, cancellationToken);
        return await SaveAsync(lottery, userId, settings, cancellationToken);
    }

    internal static async Task RefundAndCancelAsync(WalletDbContext db, Lottery lottery, CancellationToken cancellationToken)
    {
        foreach (var buyer in lottery.Tickets.GroupBy(ticket => ticket.BuyerId))
        {
            // Ticket buyers always have an account: it was debited when they bought.
            var account = await db.PracticeAccounts.FindAsync([buyer.Key], cancellationToken)
                ?? throw new InvalidOperationException("A ticket buyer has no practice account.");
            account.Balance += lottery.TicketPrice * buyer.Count();
            account.Revision = Guid.NewGuid();
        }
        lottery.Status = LotteryStatus.Cancelled;
        lottery.ClosedAtUtc = DateTimeOffset.UtcNow;
        lottery.Revision = Guid.NewGuid();
    }

    private async Task DrawAsync(Lottery lottery, LotterySettings settings, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var numbers = LotteryDraw.Winners(lottery.Seed, lottery.Id, lottery.TicketCount, lottery.PrizePercents.Count);
        var prizes = LotteryDraw.Prizes(lottery.Pool, lottery.PrizePercents);
        var tickets = lottery.Tickets.ToDictionary(ticket => ticket.Number);
        for (var place = 0; place < numbers.Length; place++)
        {
            var ticket = tickets[numbers[place]];
            ticket.Place = place + 1;
            ticket.Prize = prizes[place];
            ticket.Commission = CommissionRate.Calculate(prizes[place], lottery.CommissionBasisPoints, lottery.CommissionFlatFee);
            var account = await AccountAsync(ticket.BuyerId, settings, cancellationToken);
            account.Balance += ticket.Prize - ticket.Commission;
            account.Revision = Guid.NewGuid();
        }
        lottery.Status = LotteryStatus.Drawn;
        lottery.ClosedAtUtc = now;
    }

    private async Task<IActionResult> SaveAsync(Lottery lottery, Guid userId, LotterySettings settings, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new { error = "The lottery or a balance changed. Refresh and retry." });
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return Conflict(new { error = "The lottery or a balance changed. Refresh and retry." });
        }
        return Ok(Summarize(lottery, userId, settings));
    }

    private Task<Lottery?> LoadAsync(Guid id, CancellationToken cancellationToken) =>
        db.Lotteries.Include(lottery => lottery.Tickets).SingleOrDefaultAsync(lottery => lottery.Id == id, cancellationToken);

    private async Task<PracticeAccount> AccountAsync(Guid userId, LotterySettings settings, CancellationToken cancellationToken)
    {
        // FindAsync also returns an account already added or changed in this request.
        var account = await db.PracticeAccounts.FindAsync([userId], cancellationToken);
        if (account is null)
        {
            account = new PracticeAccount { UserId = userId, Balance = settings.StartingCredits };
            db.PracticeAccounts.Add(account);
        }
        return account;
    }

    private async Task<LotterySettings> SettingsAsync(CancellationToken cancellationToken) =>
        await db.LotterySettings.AsNoTracking().SingleOrDefaultAsync(item => item.Id == LotterySettings.SingletonId, cancellationToken)
            ?? new LotterySettings();

    private async Task<CommissionRate> RateAsync(CancellationToken cancellationToken) =>
        await db.CommissionRates.AsNoTracking().SingleOrDefaultAsync(item => item.Feature == CommissionRate.LotteryWinnings, cancellationToken)
            ?? new CommissionRate { Feature = CommissionRate.LotteryWinnings, RateBasisPoints = CommissionRate.DefaultBasisPoints };

    private static bool CanCancel(Lottery lottery, Guid userId, LotterySettings settings) =>
        lottery.Status == LotteryStatus.Open
        && (lottery.CreatorId == userId
            || (lottery.CreatedAtUtc.AddDays(settings.ExpiryDays) <= DateTimeOffset.UtcNow
                && lottery.Tickets.Any(ticket => ticket.BuyerId == userId)));

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out userId);

    // Other players are never identified; the seed stays secret until the draw.
    private static LotterySummary Summarize(Lottery lottery, Guid userId, LotterySettings settings) =>
        new(lottery.Id, lottery.Title, lottery.Status.ToString(), lottery.TicketPrice, lottery.TicketCount, lottery.TicketsSold,
            lottery.MaxTicketsPerUser, lottery.Pool, lottery.PrizePercents, lottery.CommissionBasisPoints, lottery.CommissionFlatFee,
            lottery.SeedHash, lottery.Status == LotteryStatus.Drawn ? lottery.Seed : null,
            lottery.Tickets.Where(ticket => ticket.BuyerId == userId).Select(ticket => ticket.Number).Order().ToArray(),
            lottery.Tickets.Where(ticket => ticket.Place != null).OrderBy(ticket => ticket.Place)
                .Select(ticket => new LotteryWinner(ticket.Place!.Value, ticket.Number, ticket.Prize, ticket.Commission, ticket.BuyerId == userId))
                .ToArray(),
            CanCancel(lottery, userId, settings));
}

public sealed record CreateLotteryRequest(string? Title, long TicketPrice, int TicketCount, int MaxTicketsPerUser, IReadOnlyList<int>? PrizePercents, string? DisclaimerVersion);
public sealed record BuyTicketsRequest(Guid RequestId, int Quantity, string? DisclaimerVersion);
public sealed record LotteryWinner(int Place, int TicketNumber, long Prize, long Commission, bool IsMine);
public sealed record LotterySummary(Guid Id, string Title, string Status, long TicketPrice, int TicketCount, int TicketsSold, int MaxTicketsPerUser, long Pool,
    IReadOnlyList<int> PrizePercents, int CommissionBasisPoints, long CommissionFlatFee, string SeedHash, string? Seed,
    IReadOnlyList<int> MyTickets, IReadOnlyList<LotteryWinner> Winners, bool CanCancel);
public sealed record LotteryLobby(long Balance, long MaxPool, int CommissionBasisPoints, long CommissionFlatFee, string DisclaimerVersion,
    IReadOnlyList<string> Disclaimer, IReadOnlyList<LotterySummary> Lotteries);
