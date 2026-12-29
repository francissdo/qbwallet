using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using QBWallet.Application.Security;
using QBWallet.Domain.Entities;
using QBWallet.Infrastructure.Bitcoin;
using QBWallet.Infrastructure.Identity;
using QBWallet.Infrastructure.Persistence;
using QBWallet.WebApi.Controllers;
using QBWallet.WebApi.Security;

namespace QBWallet.DevData;

/// <summary>
/// Synthetic data shaped like real use. Orders, lotteries and wallets go through the application's own
/// code, so stock, commissions, prizes, balances and encryption follow the production rules.
/// </summary>
public sealed class MockData(IServiceProvider services, int randomSeed)
{
    public const string EmailDomain = "@mock.test";
    public const string AdminEmail = "admin" + EmailDomain;
    public const int MinUsers = 5;
    public const int MaxUsers = 500;
    private const int HistoryDays = 90;

    private readonly Random _random = new(randomSeed);
    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

    public async Task GenerateAsync(int userCount, TextWriter output)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(userCount, MinUsers);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(userCount, MaxUsers);
        await using (var scope = services.CreateAsyncScope())
        {
            if (await Db(scope).Users.AnyAsync(user => user.Email!.EndsWith(EmailDomain)))
                throw new InvalidOperationException("Mock data is already there. Run \"devdata reload\" to replace it.");
        }

        var users = await CreateUsersAsync(userCount);
        await CreateStoresAsync(users);
        await CreateOrdersAsync(users);
        await CreateWalletsAsync(users);
        await CreateLotteriesAsync(users);
        await CreateActivityAsync(users);
        await SpreadOverTimeAsync();

        await using var summary = services.CreateAsyncScope();
        var db = Db(summary);
        await output.WriteLineAsync($"Created {users.Count} users, {await db.MarketplaceStores.CountAsync()} stores, " +
            $"{await db.MarketplaceProducts.CountAsync()} products, {await db.MarketplaceOrders.CountAsync()} orders, " +
            $"{await db.CryptoWallets.CountAsync()} wallets and {await db.Lotteries.CountAsync()} lotteries.");
        await output.WriteLineAsync($"Administrator: {AdminEmail}. Sign in with: devdata login {AdminEmail}");
    }

    private async Task<List<Guid>> CreateUsersAsync(int count)
    {
        var ids = new List<Guid>();
        for (var index = 0; index < count; index++)
        {
            await using var scope = services.CreateAsyncScope();
            var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser
            {
                UserName = $"external_{Guid.NewGuid():N}",
                Email = index == 0 ? AdminEmail : $"user{index:000}{EmailDomain}"
            };
            Require(await manager.CreateAsync(user));
            Require(await manager.AddLoginAsync(user, new UserLoginInfo("Google", $"mock-{index}", "Google")));
            // The last account is a new sign-up that has not set up its authenticator yet.
            if (index < count - 1)
            {
                Require(await manager.ResetAuthenticatorKeyAsync(user));
                Require(await manager.SetTwoFactorEnabledAsync(user, true));
            }
            ids.Add(user.Id);
        }
        await using var admin = services.CreateAsyncScope();
        await AdminBootstrap.GrantAsync(Db(admin), AdminEmail, TextWriter.Null);
        return ids;
    }

    private async Task CreateStoresAsync(List<Guid> users)
    {
        string[] shops = ["Corner Goods", "Harbor Crafts", "Maple Supply", "Pixel Outfitters", "Sunny Pantry", "Trail Works"];
        string[] adjectives = ["Classic", "Compact", "Handmade", "Recycled", "Travel", "Vintage"];
        string[] items = ["Backpack", "Candle", "Coffee Beans", "Desk Lamp", "Notebook", "Mug", "Poster", "T-Shirt"];

        await using var scope = services.CreateAsyncScope();
        var db = Db(scope);
        var sellers = Math.Max(2, users.Count / 3);
        for (var index = 0; index < sellers; index++)
        {
            var store = new MarketplaceStore
            {
                OwnerId = users[index + 1],
                Name = $"{shops[index % shops.Length]} {index + 1}",
                Description = "Mock store for local testing."
            };
            for (var number = _random.Next(3, 9); number > 0; number--)
            {
                var item = Pick(items);
                var product = new MarketplaceProduct
                {
                    Name = $"{Pick(adjectives)} {item}",
                    Description = $"Mock listing: {item.ToLowerInvariant()}.",
                    PriceCents = _random.Next(3, 120) * 100 - 1,
                    // Some listings are sold out, as in a real catalogue.
                    Stock = _random.Next(10) == 0 ? 0 : _random.Next(20, 200)
                };
                if (_random.Next(6) == 0)
                    product.Attachment = new MarketplaceAttachment
                    {
                        FileName = "notes.txt",
                        Content = Encoding.UTF8.GetBytes($"Mock file for {product.Name}.")
                    };
                store.Products.Add(product);
            }
            db.MarketplaceStores.Add(store);
        }
        await db.SaveChangesAsync();
    }

    private async Task CreateOrdersAsync(List<Guid> users)
    {
        for (var index = 0; index < users.Count * 3; index++)
        {
            var buyer = Pick(users);
            List<CheckoutItem> items;
            await using (var scope = services.CreateAsyncScope())
            {
                var available = await Db(scope).MarketplaceProducts.AsNoTracking()
                    .Where(product => product.Store.OwnerId != buyer && product.Stock >= 3)
                    .OrderBy(product => product.Store.Name).ThenBy(product => product.Name).ThenBy(product => product.PriceCents)
                    .ToListAsync();
                if (available.Count == 0)
                    continue;
                items = Enumerable.Range(0, _random.Next(1, 4)).Select(_ => Pick(available))
                    .DistinctBy(product => product.Id)
                    .Select(product => new CheckoutItem(product.Id, _random.Next(1, 4), product.PriceCents))
                    .ToList();
            }

            var requestId = Guid.NewGuid();
            await AsUserAsync(buyer, db => new MarketplaceOrdersController(db),
                controller => controller.Checkout(new CheckoutRequest(requestId, items), default));

            var fate = _random.Next(10);
            if (fate >= 7)
                continue;
            List<MarketplaceOrder> placed;
            await using (var scope = services.CreateAsyncScope())
                placed = await Db(scope).MarketplaceOrders.AsNoTracking().Where(order => order.RequestId == requestId).ToListAsync();
            foreach (var order in placed)
            {
                await AsUserAsync(order.SellerId, db => new MarketplaceOrdersController(db),
                    controller => fate == 0 ? controller.Cancel(order.Id, default) : controller.Fulfill(order.Id, default));
            }
        }
    }

    private async Task CreateWalletsAsync(List<Guid> users)
    {
        // Wallet creation asks a regtest node for its status, so none has to be installed for mock data.
        using var http = new HttpClient(new OfflineRegtestNode());
        var node = new RegtestNodeClient(true, "http://127.0.0.1:1/", "mock", "mock", http);
        foreach (var userId in users.Where((_, index) => index % 3 != 2))
        {
            await using var scope = services.CreateAsyncScope();
            var db = Db(scope);
            var wallets = new RegtestWalletService(db, scope.ServiceProvider.GetRequiredService<ICryptoProviderFactory>(), node);
            var (wallet, _) = await wallets.CreateAsync(userId);
            for (var number = _random.Next(6); number > 0; number--)
            {
                db.TransactionRecords.Add(new TransactionRecord
                {
                    CryptoWalletId = wallet.Id,
                    TransactionId = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)),
                    Direction = _random.Next(3) == 0 ? "Sent" : "Received",
                    AmountSatoshis = _random.Next(1_000, 5_000_000),
                    Status = _random.Next(5) == 0 ? "Pending" : "Confirmed"
                });
            }
            await db.SaveChangesAsync();
        }
    }

    private async Task CreateLotteriesAsync(List<Guid> users)
    {
        const string disclaimer = LotteryController.DisclaimerVersion;
        for (var index = 0; index < Math.Max(3, users.Count / 4); index++)
        {
            var creator = users[index % users.Count];
            var title = $"Mock draw {index + 1}";
            var request = new CreateLotteryRequest(title, 10, 12, 4, index % 2 == 0 ? [100] : [60, 30, 10], disclaimer);
            await AsUserAsync(creator, db => new LotteryController(db), controller => controller.Create(request, default));
            Guid lotteryId;
            await using (var scope = services.CreateAsyncScope())
                lotteryId = await Db(scope).Lotteries.Where(lottery => lottery.Title == title).Select(lottery => lottery.Id).SingleAsync();

            // In turn: filled and drawn, partly sold, cancelled with refunds.
            var kind = index % 3;
            var buyers = kind == 0 ? 3 : 1;
            for (var buyer = 0; buyer < buyers; buyer++)
            {
                await AsUserAsync(users[(index + buyer + 1) % users.Count], db => new LotteryController(db),
                    controller => controller.Buy(lotteryId, new BuyTicketsRequest(Guid.NewGuid(), 4, disclaimer), default));
            }
            if (kind == 2)
                await AsUserAsync(creator, db => new LotteryController(db), controller => controller.Cancel(lotteryId, default));
        }
    }

    private async Task CreateActivityAsync(List<Guid> users)
    {
        await using var scope = services.CreateAsyncScope();
        var db = Db(scope);

        var suspendedId = users[^2];
        var suspended = await db.Users.SingleAsync(user => user.Id == suspendedId);
        suspended.IsSuspended = true;
        db.AdminAuditEntries.Add(new AdminAuditEntry
        {
            AdminId = users[0],
            Action = "suspend-user",
            TargetType = "User",
            TargetId = suspended.Id.ToString(),
            Reason = "Mock data: suspended account for testing."
        });

        (int Level, string Category, string Message)[] events =
        [
            (2, "QBWallet.Requests", "POST /api/marketplace/orders returned 200 in 84 ms"),
            (2, "QBWallet.WebApi.Controllers.AuthController", "User signed in."),
            (3, "QBWallet.WebApi.Controllers.AuthController", "Invalid authenticator code."),
            (3, "QBWallet.Requests", "GET /api/lottery returned 200 in 3512 ms"),
            (4, "QBWallet.Requests", "POST /api/wallet returned 500 in 120 ms")
        ];
        for (var index = 0; index < users.Count * 8; index++)
        {
            // Mostly routine events, a few warnings, the odd error.
            var roll = _random.Next(100);
            var entry = events[roll < 40 ? 0 : roll < 80 ? 1 : roll < 90 ? 2 : roll < 97 ? 3 : 4];
            db.LogEntries.Add(new LogEntry
            {
                AtUtc = Past(30),
                Level = entry.Level,
                Category = entry.Category,
                Message = "[mock] " + entry.Message,
                UserId = Pick(users),
                Server = Environment.MachineName
            });
        }
        await db.SaveChangesAsync();
    }

    /// <summary>The application stamps new rows with the current time; history needs to look older.</summary>
    private async Task SpreadOverTimeAsync()
    {
        await using var scope = services.CreateAsyncScope();
        var db = Db(scope);

        foreach (var store in await db.MarketplaceStores.Include(item => item.Products).ToListAsync())
        {
            store.CreatedAtUtc = _now.AddDays(-HistoryDays - _random.Next(1, 30));
            foreach (var product in store.Products)
                product.CreatedAtUtc = store.CreatedAtUtc.AddHours(_random.Next(1, 24));
        }
        foreach (var order in await db.MarketplaceOrders.ToListAsync())
            order.CreatedAtUtc = Past(HistoryDays);
        foreach (var wallet in await db.CryptoWallets.Include(item => item.Transactions).ToListAsync())
        {
            wallet.CreatedAtUtc = Past(HistoryDays);
            var age = (_now - wallet.CreatedAtUtc).TotalMinutes;
            foreach (var transaction in wallet.Transactions)
                transaction.CreatedAtUtc = wallet.CreatedAtUtc.AddMinutes(age * _random.NextDouble());
        }
        foreach (var lottery in await db.Lotteries.Include(item => item.Tickets).ToListAsync())
        {
            // Within the default expiry, so open lotteries are still current.
            lottery.CreatedAtUtc = Past(20);
            var sold = lottery.CreatedAtUtc.AddMinutes(30);
            foreach (var ticket in lottery.Tickets)
                ticket.PurchasedAtUtc = sold;
            if (lottery.ClosedAtUtc is not null)
                lottery.ClosedAtUtc = sold;
        }
        await db.SaveChangesAsync();
    }

    private async Task AsUserAsync<TController>(Guid userId, Func<WalletDbContext, TController> create,
        Func<TController, Task<IActionResult>> action) where TController : ControllerBase
    {
        await using var scope = services.CreateAsyncScope();
        var controller = create(Db(scope));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", userId.ToString())], "mock"))
            }
        };
        if (await action(controller) is not OkObjectResult)
            throw new InvalidOperationException($"The application rejected mock data in {typeof(TController).Name}.");
    }

    private static WalletDbContext Db(AsyncServiceScope scope) => scope.ServiceProvider.GetRequiredService<WalletDbContext>();

    private T Pick<T>(IReadOnlyList<T> items) => items[_random.Next(items.Count)];

    private DateTimeOffset Past(int days) => _now.AddMinutes(-_random.Next(60, days * 24 * 60));

    private static void Require(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(string.Join("; ", result.Errors.Select(error => error.Description)));
    }

    private sealed class OfflineRegtestNode : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var zero = new string('0', 64);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    $$$"""{"result":{"chain":"regtest","blocks":0,"headers":0,"bestblockhash":"{{{zero}}}","difficulty":1,"mediantime":1,"verificationprogress":1,"chainwork":"{{{zero}}}","pruned":false},"error":null,"id":1}""",
                    Encoding.UTF8, "application/json")
            });
        }
    }
}
