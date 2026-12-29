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

/// <summary>Test-mode ordering. Stock and commission are recorded, but no money moves.</summary>
[ApiController]
[Route("api/marketplace")]
[Authorize(Policy = "MfaCompleted")]
public sealed class MarketplaceOrdersController(WalletDbContext db) : ControllerBase
{
    private const int MaxLines = 50;
    private const int MaxQuantity = 99;
    private const int ListSize = 50;

    [HttpPost("orders")]
    [EnableRateLimiting("marketplace-checkout")]
    public async Task<IActionResult> Checkout([FromBody] CheckoutRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        var items = request.Items;
        if (request.RequestId == Guid.Empty || items is null || items.Count is 0 or > MaxLines
            || items.Any(item => item is null || item.Quantity is < 1 or > MaxQuantity)
            || items.Select(item => item.ProductId).Distinct().Count() != items.Count)
            return BadRequest(new { error = $"Provide a request ID and 1 to {MaxLines} different products with quantities from 1 to {MaxQuantity}." });

        // A retried request returns the original orders instead of ordering twice.
        var existing = await OrdersForRequestAsync(userId, request.RequestId, cancellationToken);
        if (existing.Count > 0)
            return Ok(existing.Select(Summarize));
        if (!(await db.CurrentAppSettingsAsync(cancellationToken)).MarketplaceEnabled)
            return Conflict(new { error = "The marketplace is turned off." });

        var ids = items.Select(item => item.ProductId).ToArray();
        var products = await db.MarketplaceProducts.Include(product => product.Store)
            .Where(product => ids.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);
        foreach (var item in items)
        {
            if (!products.TryGetValue(item.ProductId, out var product))
                return Conflict(new { error = "A product in your cart is no longer available." });
            if (product.Store.OwnerId == userId)
                return BadRequest(new { error = "You cannot order from your own store." });
            if (product.PriceCents != item.ExpectedPriceCents)
                return Conflict(new { error = $"The price of \"{product.Name}\" changed. Review your cart." });
            if (product.Stock < item.Quantity)
                return Conflict(new { error = $"Not enough stock for \"{product.Name}\"." });
        }

        var rate = await RateAsync(cancellationToken);
        var orders = new List<MarketplaceOrder>();
        foreach (var storeItems in items.GroupBy(item => products[item.ProductId].StoreId))
        {
            var store = products[storeItems.First().ProductId].Store;
            var order = new MarketplaceOrder
            {
                RequestId = request.RequestId,
                BuyerId = userId,
                SellerId = store.OwnerId,
                StoreId = store.Id,
                StoreName = store.Name
            };
            foreach (var item in storeItems)
            {
                var product = products[item.ProductId];
                product.Stock -= item.Quantity;
                product.Revision = Guid.NewGuid();
                order.Lines.Add(new MarketplaceOrderLine
                {
                    ProductId = product.Id,
                    ProductName = product.Name,
                    UnitPriceCents = product.PriceCents,
                    Quantity = item.Quantity
                });
            }
            order.SubtotalCents = order.Lines.Sum(line => line.UnitPriceCents * line.Quantity);
            order.PlatformFeeCents = CommissionRate.Calculate(order.SubtotalCents, rate.RateBasisPoints, rate.FlatFee);
            orders.Add(order);
        }

        db.MarketplaceOrders.AddRange(orders);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new { error = "Stock changed while ordering. Review your cart and retry." });
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return Conflict(new { error = "This order was already submitted. Check your purchases." });
        }
        return Ok(orders.Select(Summarize));
    }

    [HttpGet("orders")]
    public async Task<IActionResult> Purchases(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        var orders = await LatestAsync(db.MarketplaceOrders.Where(order => order.BuyerId == userId), cancellationToken);
        return Ok(orders.Select(Summarize));
    }

    [HttpGet("store/orders")]
    public async Task<IActionResult> Sales(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        var mine = db.MarketplaceOrders.Where(order => order.SellerId == userId);
        var active = mine.Where(order => order.Status != MarketplaceOrderStatus.Cancelled);
        var count = await active.CountAsync(cancellationToken);
        var gross = await active.SumAsync(order => order.SubtotalCents, cancellationToken);
        var fees = await active.SumAsync(order => order.PlatformFeeCents, cancellationToken);
        var orders = await LatestAsync(mine, cancellationToken);
        var rate = await RateAsync(cancellationToken);
        return Ok(new SalesReport(count, gross, fees, gross - fees, rate.RateBasisPoints, rate.FlatFee, orders.Select(Summarize).ToArray()));
    }

    [HttpPost("store/orders/{id:guid}/fulfill")]
    public async Task<IActionResult> Fulfill(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        var order = await db.MarketplaceOrders.Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id && item.SellerId == userId, cancellationToken);
        if (order is null)
            return NotFound();
        return await CloseAsync(order, MarketplaceOrderStatus.Fulfilled, cancellationToken);
    }

    [HttpPost("orders/{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        var order = await db.MarketplaceOrders.Include(item => item.Lines)
            .SingleOrDefaultAsync(item => item.Id == id && (item.BuyerId == userId || item.SellerId == userId), cancellationToken);
        if (order is null)
            return NotFound();
        return await CloseAsync(order, MarketplaceOrderStatus.Cancelled, cancellationToken);
    }

    private async Task<IActionResult> CloseAsync(MarketplaceOrder order, MarketplaceOrderStatus status, CancellationToken cancellationToken)
    {
        if (order.Status != MarketplaceOrderStatus.Placed)
            return Conflict(new { error = $"The order is already {order.Status.ToString().ToLowerInvariant()}." });
        order.Status = status;
        if (status == MarketplaceOrderStatus.Cancelled)
            await RestockAsync(db, order, cancellationToken);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new { error = "The order or its stock changed. Refresh and retry." });
        }
        return Ok(Summarize(order));
    }

    internal static async Task RestockAsync(WalletDbContext db, MarketplaceOrder order, CancellationToken cancellationToken)
    {
        var ids = order.Lines.Select(line => line.ProductId).ToArray();
        var products = await db.MarketplaceProducts.Where(product => ids.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);
        foreach (var line in order.Lines)
        {
            if (!products.TryGetValue(line.ProductId, out var product))
                continue;
            product.Stock = Math.Min(product.Stock + line.Quantity, 1_000_000);
            product.Revision = Guid.NewGuid();
        }
    }

    private async Task<CommissionRate> RateAsync(CancellationToken cancellationToken) =>
        await db.CommissionRates.AsNoTracking().SingleOrDefaultAsync(item => item.Feature == CommissionRate.MarketplaceSale, cancellationToken)
            ?? new CommissionRate { Feature = CommissionRate.MarketplaceSale, RateBasisPoints = CommissionRate.DefaultBasisPoints };

    private Task<List<MarketplaceOrder>> OrdersForRequestAsync(Guid buyerId, Guid requestId, CancellationToken cancellationToken) =>
        db.MarketplaceOrders.AsNoTracking().Include(order => order.Lines)
            .Where(order => order.BuyerId == buyerId && order.RequestId == requestId)
            .ToListAsync(cancellationToken);

    private static Task<List<MarketplaceOrder>> LatestAsync(IQueryable<MarketplaceOrder> query, CancellationToken cancellationToken) =>
        query.AsNoTracking().Include(order => order.Lines)
            .OrderByDescending(order => order.CreatedAtUtc).ThenBy(order => order.Id)
            .Take(ListSize).ToListAsync(cancellationToken);

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out userId);

    private static OrderSummary Summarize(MarketplaceOrder order) =>
        new(order.Id, order.StoreName, order.Status.ToString(), order.SubtotalCents, order.PlatformFeeCents, order.CreatedAtUtc,
            order.Lines.OrderBy(line => line.ProductName)
                .Select(line => new OrderLineSummary(line.ProductName, line.UnitPriceCents, line.Quantity)).ToArray());
}

public sealed record CheckoutItem(Guid ProductId, int Quantity, long ExpectedPriceCents);
public sealed record CheckoutRequest(Guid RequestId, IReadOnlyList<CheckoutItem>? Items);
public sealed record OrderLineSummary(string ProductName, long UnitPriceCents, int Quantity);
public sealed record OrderSummary(Guid Id, string StoreName, string Status, long SubtotalCents, long PlatformFeeCents, DateTimeOffset CreatedAtUtc, IReadOnlyList<OrderLineSummary> Lines);
public sealed record SalesReport(int OrderCount, long GrossCents, long PlatformFeeCents, long NetCents,
    int CommissionBasisPoints, long CommissionFlatFeeCents, IReadOnlyList<OrderSummary> Orders);
