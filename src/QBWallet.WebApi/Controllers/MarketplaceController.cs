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

[ApiController]
[Route("api/marketplace")]
[Authorize(Policy = "MfaCompleted")]
public sealed class MarketplaceController(WalletDbContext db) : ControllerBase
{
    private const int PageSize = 50;
    private const int MaxAttachmentBytes = 2_000_000;

    [HttpGet("products")]
    public async Task<IActionResult> Catalog([FromQuery] int skip = 0, CancellationToken cancellationToken = default)
    {
        if (skip < 0 || skip > 1_000_000)
            return BadRequest(new { error = "Invalid page offset." });
        return Ok(await PageAsync(db.MarketplaceProducts.AsNoTracking(), skip, false, cancellationToken));
    }

    [HttpGet("store")]
    public async Task<IActionResult> MyStore(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        var store = await db.MarketplaceStores.AsNoTracking()
            .Where(item => item.OwnerId == userId)
            .Select(item => new StoreSummary(item.Id, item.Name, item.Description))
            .SingleOrDefaultAsync(cancellationToken);
        return store is null ? NotFound() : Ok(store);
    }

    [HttpPost("store")]
    public async Task<IActionResult> CreateStore([FromBody] CreateStoreRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 100 || request.Description?.Length > 2000)
            return BadRequest(new { error = "A store name up to 100 characters and description up to 2000 characters are required." });
        if (!(await db.CurrentAppSettingsAsync(cancellationToken)).MarketplaceEnabled)
            return Conflict(new { error = "The marketplace is turned off." });
        if (await db.MarketplaceStores.AnyAsync(store => store.OwnerId == userId, cancellationToken))
            return Conflict(new { error = "You already have a store." });

        var store = new MarketplaceStore { OwnerId = userId, Name = request.Name.Trim(), Description = request.Description?.Trim() ?? "" };
        db.MarketplaceStores.Add(store);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return Conflict(new { error = "You already have a store." });
        }
        return Ok(new StoreSummary(store.Id, store.Name, store.Description));
    }

    [HttpGet("store/products")]
    public async Task<IActionResult> MyProducts([FromQuery] int skip = 0, CancellationToken cancellationToken = default)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        if (skip < 0 || skip > 1_000_000)
            return BadRequest(new { error = "Invalid page offset." });
        var products = db.MarketplaceProducts.AsNoTracking().Where(product => product.Store.OwnerId == userId);
        return Ok(await PageAsync(products, skip, true, cancellationToken));
    }

    [HttpPost("store/products")]
    public async Task<IActionResult> CreateProduct([FromBody] ProductRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        if (!ValidProduct(request.Name, request.Description, request.PriceCents, request.Stock))
            return BadRequest(new { error = "Enter a valid product name, description, price and stock quantity." });
        if (!(await db.CurrentAppSettingsAsync(cancellationToken)).MarketplaceEnabled)
            return Conflict(new { error = "The marketplace is turned off." });
        var store = await db.MarketplaceStores.SingleOrDefaultAsync(item => item.OwnerId == userId, cancellationToken);
        if (store is null)
            return NotFound(new { error = "Create a store first." });
        var product = new MarketplaceProduct
        {
            StoreId = store.Id,
            Name = request.Name!.Trim(),
            Description = request.Description?.Trim() ?? "",
            PriceCents = request.PriceCents,
            Stock = request.Stock
        };
        db.MarketplaceProducts.Add(product);
        await db.SaveChangesAsync(cancellationToken);
        return Ok(Summarize(product, store.Name, null));
    }

    [HttpPut("store/products/{id:guid}")]
    public async Task<IActionResult> UpdateProduct(Guid id, [FromBody] UpdateProductRequest request, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        if (!ValidProduct(request.Name, request.Description, request.PriceCents, request.Stock) || request.Revision == Guid.Empty)
            return BadRequest(new { error = "Enter valid product details and a revision." });
        var product = await db.MarketplaceProducts.Include(item => item.Store)
            .SingleOrDefaultAsync(item => item.Id == id && item.Store.OwnerId == userId, cancellationToken);
        if (product is null)
            return NotFound();
        db.Entry(product).Property(item => item.Revision).OriginalValue = request.Revision;
        product.Name = request.Name!.Trim();
        product.Description = request.Description?.Trim() ?? "";
        product.PriceCents = request.PriceCents;
        product.Stock = request.Stock;
        product.Revision = Guid.NewGuid();
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new { error = "The product changed. Refresh and retry." });
        }
        var attachmentName = await db.MarketplaceAttachments.Where(item => item.ProductId == product.Id)
            .Select(item => item.FileName).SingleOrDefaultAsync(cancellationToken);
        return Ok(Summarize(product, product.Store.Name, attachmentName));
    }

    [HttpPut("store/products/{id:guid}/attachment")]
    [RequestSizeLimit(MaxAttachmentBytes + 100_000)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxAttachmentBytes + 100_000, ValueCountLimit = 8, MultipartHeadersCountLimit = 8, MultipartHeadersLengthLimit = 8192)]
    [EnableRateLimiting("marketplace-upload")]
    public async Task<IActionResult> UploadAttachment(
        Guid id,
        [FromQuery] Guid revision,
        [FromForm] IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        if (revision == Guid.Empty || file is null || file.Length <= 0 || file.Length > MaxAttachmentBytes)
            return BadRequest(new { error = "Provide a revision and a file of at most 2,000,000 bytes." });
        var fileName = Path.GetFileName(file.FileName.Replace('\\', '/')).Trim();
        if (string.IsNullOrWhiteSpace(fileName) || fileName is "." or ".." || fileName.Length > 120 || fileName.Any(char.IsControl))
            return BadRequest(new { error = "The file name is invalid." });

        var product = await db.MarketplaceProducts.Include(item => item.Store)
            .SingleOrDefaultAsync(item => item.Id == id && item.Store.OwnerId == userId, cancellationToken);
        if (product is null)
            return NotFound();
        if (product.Revision != revision)
            return Conflict(new { error = "The product changed. Refresh and retry." });

        await using var input = file.OpenReadStream();
        using var buffer = new MemoryStream((int)file.Length);
        var chunk = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxAttachmentBytes)
                return BadRequest(new { error = "The file exceeds the 2,000,000-byte limit." });
            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }
        if (buffer.Length == 0)
            return BadRequest(new { error = "The file must not be empty." });

        var attachment = await db.MarketplaceAttachments.SingleOrDefaultAsync(item => item.ProductId == id, cancellationToken);
        if (attachment is null)
        {
            attachment = new MarketplaceAttachment { ProductId = id };
            db.MarketplaceAttachments.Add(attachment);
        }
        attachment.FileName = fileName;
        attachment.Content = buffer.ToArray();
        db.Entry(product).Property(item => item.Revision).OriginalValue = revision;
        product.Revision = Guid.NewGuid();
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new { error = "The product changed. Refresh and retry." });
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return Conflict(new { error = "The attachment changed. Refresh and retry." });
        }
        return Ok(Summarize(product, product.Store.Name, fileName));
    }

    [HttpGet("store/products/{id:guid}/attachment")]
    public async Task<IActionResult> DownloadAttachment(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        var attachment = await db.MarketplaceAttachments.AsNoTracking()
            .Where(item => item.ProductId == id && item.Product.Store.OwnerId == userId)
            .Select(item => new { item.FileName, item.Content })
            .SingleOrDefaultAsync(cancellationToken);
        return attachment is null
            ? NotFound()
            : File(attachment.Content, "application/octet-stream", attachment.FileName);
    }

    [HttpDelete("store/products/{id:guid}/attachment")]
    public async Task<IActionResult> DeleteAttachment(Guid id, [FromQuery] Guid revision, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        if (revision == Guid.Empty)
            return BadRequest(new { error = "A product revision is required." });
        var product = await db.MarketplaceProducts.Include(item => item.Store)
            .SingleOrDefaultAsync(item => item.Id == id && item.Store.OwnerId == userId, cancellationToken);
        if (product is null)
            return NotFound();
        if (product.Revision != revision)
            return Conflict(new { error = "The product changed. Refresh and retry." });
        var attachment = await db.MarketplaceAttachments.SingleOrDefaultAsync(item => item.ProductId == id, cancellationToken);
        if (attachment is null)
            return NotFound();
        db.MarketplaceAttachments.Remove(attachment);
        db.Entry(product).Property(item => item.Revision).OriginalValue = revision;
        product.Revision = Guid.NewGuid();
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new { error = "The product changed. Refresh and retry." });
        }
        return Ok(Summarize(product, product.Store.Name, null));
    }

    [HttpDelete("store/products/{id:guid}")]
    public async Task<IActionResult> DeleteProduct(Guid id, [FromQuery] Guid revision, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        if (revision == Guid.Empty)
            return BadRequest(new { error = "A product revision is required." });
        var product = await db.MarketplaceProducts
            .SingleOrDefaultAsync(item => item.Id == id && item.Store.OwnerId == userId, cancellationToken);
        if (product is null)
            return NotFound();
        db.Entry(product).Property(item => item.Revision).OriginalValue = revision;
        db.MarketplaceProducts.Remove(product);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new { error = "The product changed. Refresh and retry." });
        }
        return NoContent();
    }

    private bool TryGetUserId(out Guid userId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub"), out userId);

    private static bool ValidProduct(string? name, string? description, long priceCents, int stock) =>
        !string.IsNullOrWhiteSpace(name) && name.Length <= 120 && (description?.Length ?? 0) <= 4000
        && priceCents is >= 1 and <= 999_999_999 && stock is >= 0 and <= 1_000_000;

    private static async Task<ProductPage> PageAsync(IQueryable<MarketplaceProduct> query, int skip, bool includePrivateName, CancellationToken cancellationToken)
    {
        var products = await query.OrderByDescending(item => item.CreatedAtUtc).ThenBy(item => item.Id)
            .Skip(skip).Take(PageSize + 1)
            .Select(item => new ProductSummary(item.Id, item.StoreId, item.Store.Name, item.Name, item.Description,
                item.PriceCents, item.Stock, item.Revision, item.Attachment != null,
                includePrivateName && item.Attachment != null ? item.Attachment.FileName : null))
            .ToListAsync(cancellationToken);
        return new ProductPage(products.Take(PageSize).ToArray(), products.Count > PageSize);
    }

    private static ProductSummary Summarize(MarketplaceProduct product, string storeName, string? attachmentName) =>
        new(product.Id, product.StoreId, storeName, product.Name, product.Description, product.PriceCents, product.Stock,
            product.Revision, attachmentName is not null, attachmentName);
}

public sealed record CreateStoreRequest(string? Name, string? Description);
public sealed record ProductRequest(string? Name, string? Description, long PriceCents, int Stock);
public sealed record UpdateProductRequest(string? Name, string? Description, long PriceCents, int Stock, Guid Revision);

public sealed record StoreSummary(Guid Id, string Name, string Description);
public sealed record ProductSummary(Guid Id, Guid StoreId, string StoreName, string Name, string Description, long PriceCents, int Stock, Guid Revision, bool HasAttachment, string? AttachmentName);
public sealed record ProductPage(IReadOnlyList<ProductSummary> Items, bool HasMore);
