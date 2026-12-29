using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QBWallet.Domain.Entities;
using QBWallet.Infrastructure.Persistence;

namespace QBWallet.WebApi.Controllers;

/// <summary>Corrections to orders, catalog and lotteries. Lottery seeds and results cannot be edited.</summary>
public sealed class AdminOperationsController(WalletDbContext db) : AdminControllerBase(db)
{
    [HttpGet("orders")]
    public async Task<IActionResult> Orders(CancellationToken cancellationToken) =>
        Ok(await Db.MarketplaceOrders.AsNoTracking().OrderByDescending(order => order.CreatedAtUtc).Take(PageSize)
            .Select(order => new AdminOrderRow(order.Id, order.StoreName,
                Db.Users.Where(user => user.Id == order.BuyerId).Select(user => user.Email ?? user.UserName).FirstOrDefault(),
                order.Status.ToString(), order.SubtotalCents, order.PlatformFeeCents, order.CreatedAtUtc))
            .ToListAsync(cancellationToken));

    [HttpPost("orders/{id:guid}/status")]
    public async Task<IActionResult> SetOrderStatus(Guid id, [FromBody] OrderCorrection request, CancellationToken cancellationToken)
    {
        if (!ValidReason(request.Reason))
            return ReasonRequired();
        if (!Enum.TryParse<MarketplaceOrderStatus>(request.Status, out var status) || !Enum.IsDefined(status))
            return BadRequest(new { error = "Unknown order status." });
        var order = await Db.MarketplaceOrders.Include(item => item.Lines).SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (order is null)
            return NotFound();
        // Cancelled is final because its stock has already been returned.
        if (order.Status == MarketplaceOrderStatus.Cancelled || order.Status == status)
            return Conflict(new { error = $"A {order.Status.ToString().ToLowerInvariant()} order cannot be changed to {status.ToString().ToLowerInvariant()}." });

        var before = order.Status;
        order.Status = status;
        if (status == MarketplaceOrderStatus.Cancelled)
            await MarketplaceOrdersController.RestockAsync(Db, order, cancellationToken);
        Audit("set-order-status", "Order", id, $"{before} -> {status}", request.Reason!);
        return await SaveAsync(cancellationToken);
    }

    [HttpGet("products")]
    public async Task<IActionResult> Products([FromQuery] string? search, CancellationToken cancellationToken)
    {
        var term = search?.Trim() ?? string.Empty;
        if (term.Length > 120)
            return BadRequest(new { error = "Invalid search." });
        return Ok(await Db.MarketplaceProducts.AsNoTracking()
            .Where(product => term == string.Empty || product.Name.Contains(term) || product.Store.Name.Contains(term))
            .OrderByDescending(product => product.CreatedAtUtc).Take(PageSize)
            .Select(product => new AdminProductRow(product.Id, product.StoreId, product.Store.Name, product.Store.Description,
                product.Name, product.Description, product.PriceCents, product.Stock, product.Revision))
            .ToListAsync(cancellationToken));
    }

    [HttpPut("stores/{id:guid}")]
    public async Task<IActionResult> UpdateStore(Guid id, [FromBody] StoreCorrection request, CancellationToken cancellationToken)
    {
        if (!ValidReason(request.Reason))
            return ReasonRequired();
        var name = request.Name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > 100 || request.Description?.Length > 2000)
            return BadRequest(new { error = "A store name up to 100 characters and description up to 2000 characters are required." });
        var store = await Db.MarketplaceStores.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (store is null)
            return NotFound();
        var details = $"name: {store.Name} -> {name}; description: {store.Description} -> {request.Description?.Trim()}";
        store.Name = name;
        store.Description = request.Description?.Trim() ?? string.Empty;
        Audit("update-store", "Store", id, details, request.Reason!);
        return await SaveAsync(cancellationToken);
    }

    [HttpPut("products/{id:guid}")]
    public async Task<IActionResult> UpdateProduct(Guid id, [FromBody] ProductCorrection request, CancellationToken cancellationToken)
    {
        if (!ValidReason(request.Reason))
            return ReasonRequired();
        var name = request.Name?.Trim() ?? string.Empty;
        if (name.Length is 0 or > 120 || request.Description?.Length > 4000
            || request.PriceCents is < 1 or > 999_999_999 || request.Stock is < 0 or > 1_000_000)
            return BadRequest(new { error = "Enter a valid product name, description, price and stock quantity." });
        var product = await Db.MarketplaceProducts.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (product is null)
            return NotFound();
        if (product.Revision != request.Revision)
            return Conflict(new { error = "The product changed. Refresh and retry." });
        var details = $"name: {product.Name} -> {name}; price: {product.PriceCents} -> {request.PriceCents}; stock: {product.Stock} -> {request.Stock}";
        product.Name = name;
        product.Description = request.Description?.Trim() ?? string.Empty;
        product.PriceCents = request.PriceCents;
        product.Stock = request.Stock;
        product.Revision = Guid.NewGuid();
        Audit("update-product", "Product", id, details, request.Reason!);
        return await SaveAsync(cancellationToken);
    }

    [HttpDelete("products/{id:guid}")]
    public async Task<IActionResult> RemoveProduct(Guid id, [FromQuery] string? reason, CancellationToken cancellationToken)
    {
        if (!ValidReason(reason))
            return ReasonRequired();
        var product = await Db.MarketplaceProducts.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (product is null)
            return NotFound();
        Db.MarketplaceProducts.Remove(product);
        Audit("remove-product", "Product", id, $"name: {product.Name}; price: {product.PriceCents}; stock: {product.Stock}", reason!);
        return await SaveAsync(cancellationToken);
    }

    [HttpGet("lotteries")]
    public async Task<IActionResult> Lotteries(CancellationToken cancellationToken) =>
        Ok(await Db.Lotteries.AsNoTracking().OrderByDescending(lottery => lottery.CreatedAtUtc).Take(PageSize)
            .Select(lottery => new AdminLotteryRow(lottery.Id, lottery.Title, lottery.Status.ToString(), lottery.TicketPrice,
                lottery.TicketsSold, lottery.TicketCount, lottery.CreatedAtUtc))
            .ToListAsync(cancellationToken));

    [HttpPost("lotteries/{id:guid}/cancel")]
    public async Task<IActionResult> CancelLottery(Guid id, [FromBody] AdminReason request, CancellationToken cancellationToken)
    {
        if (!ValidReason(request.Reason))
            return ReasonRequired();
        var lottery = await Db.Lotteries.Include(item => item.Tickets).SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (lottery is null)
            return NotFound();
        if (lottery.Status != LotteryStatus.Open)
            return Conflict(new { error = "Only an open lottery can be cancelled." });
        await LotteryController.RefundAndCancelAsync(Db, lottery, cancellationToken);
        Audit("cancel-lottery", "Lottery", id, $"refunded {lottery.TicketsSold} tickets at {lottery.TicketPrice}", request.Reason!);
        return await SaveAsync(cancellationToken);
    }
}

public sealed record AdminOrderRow(Guid Id, string StoreName, string? Buyer, string Status, long SubtotalCents, long PlatformFeeCents, DateTimeOffset CreatedAtUtc);
public sealed record AdminProductRow(Guid Id, Guid StoreId, string StoreName, string StoreDescription, string Name, string Description,
    long PriceCents, int Stock, Guid Revision);
public sealed record AdminLotteryRow(Guid Id, string Title, string Status, long TicketPrice, int TicketsSold, int TicketCount, DateTimeOffset CreatedAtUtc);
public sealed record OrderCorrection(string? Status, string? Reason);
public sealed record StoreCorrection(string? Name, string? Description, string? Reason);
public sealed record ProductCorrection(string? Name, string? Description, long PriceCents, int Stock, Guid Revision, string? Reason);
public sealed record AdminReason(string? Reason);
