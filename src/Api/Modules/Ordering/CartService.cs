using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Modules.Catalog;
using Gearnix.Api.Modules.Catalog.Dtos;
using Gearnix.Api.Modules.Inventory;
using Gearnix.Api.Modules.Inventory.Dtos;
using Gearnix.Api.Modules.Ordering.Dtos;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>
/// The Customer's cart (Workflow.md §7.6). It never reserves stock and stores no prices: every read shows the current
/// price from Catalog and the current stock status from Inventory, and checkout re-validates everything.
/// </summary>
public sealed class CartService(
    CartRepository carts,
    ICatalogService catalog,
    IInventoryService inventory,
    TimeProvider timeProvider)
{
    /// <summary>
    /// At most 20 different SKUs per cart (Workflow.md §7.6), so the cart is always returned whole, without pages.
    /// </summary>
    public const int MaxLines = 20;

    /// <summary>
    /// The Customer's whole cart, sorted by product name, then SKU code. Reading never creates a cart. Costs at most
    /// three queries, whatever the number of lines: the lines, their SKUs, their stock statuses.
    /// </summary>
    public async Task<CartResponse> GetAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var items = await carts.GetItemsAsync(customerId, cancellationToken);
        if (items.Count == 0)
        {
            return CartResponse.Empty;
        }

        var skus = await catalog.GetSkusForCheckoutAsync(items.Select(i => i.SkuId).ToList(), cancellationToken);

        // A cart line's SKU always exists (foreign key, SKUs are never deleted). A missing one is a bug, not an empty
        // field, so the request fails and is logged (the same rule as ADR 0011).
        var lines = items
            .Select(item => (Item: item, Sku: skus.GetValueOrDefault(item.SkuId)
                ?? throw new InvalidOperationException($"Catalog has no SKU {item.SkuId} for a cart line.")))
            .ToList();

        var orderableIds = lines.Where(l => l.Sku.IsOrderable).Select(l => l.Sku.SkuId).ToList();
        var statuses = orderableIds.Count == 0
            ? new Dictionary<Guid, StockStatus>()
            : await inventory.GetStockStatusAsync(orderableIds, cancellationToken);

        var responseLines = lines
            // Culture-aware for product names, so Vietnamese letters such as "Đ" sort next to "D", not after "Z".
            // SKU codes are upper-case ASCII, where ordinal order is exact.
            .OrderBy(l => l.Sku.ProductName, StringComparer.InvariantCulture)
            .ThenBy(l => l.Sku.SkuCode, StringComparer.Ordinal)
            .Select(l => ToLine(l.Sku, l.Item.Quantity, statuses))
            .ToList();
        return new CartResponse(responseLines, responseLines.Sum(l => l.LineTotal ?? 0m));
    }

    /// <summary>
    /// Sets the quantity of a SKU in the Customer's cart, creating the cart and the line when needed, and returns the
    /// updated cart. A SKU that does not exist or cannot be ordered gives <see cref="OrderingErrors.NotFound"/>; a new
    /// line in a cart that already has <see cref="MaxLines"/> lines gives <see cref="OrderingErrors.CartFull"/>.
    /// Out-of-stock SKUs are accepted: the cart reserves nothing.
    /// </summary>
    public async Task<Result<CartResponse>> SetItemAsync(
        Guid customerId, Guid skuId, int quantity, CancellationToken cancellationToken)
    {
        // Checked before the transaction opens, to keep it short (Rule.md §3). If the SKU is deactivated between this
        // check and the commit, the line simply shows as unavailable, and checkout re-checks everything (§7.6).
        var skus = await catalog.GetSkusForCheckoutAsync([skuId], cancellationToken);
        if (!skus.TryGetValue(skuId, out var sku) || !sku.IsOrderable)
        {
            return OrderingErrors.NotFound;
        }

        await using (var transaction = await carts.BeginTransactionAsync(cancellationToken))
        {
            // The upsert locks the cart's row, so the count below cannot change before this transaction ends: two
            // requests adding the 20th and 21st lines at the same moment run one after the other.
            var cartId = await carts.UpsertCartAsync(customerId, UtcClock.UtcNow(timeProvider), cancellationToken);
            if (await carts.CountOtherLinesAsync(cartId, skuId, cancellationToken) >= MaxLines)
            {
                // Disposing the transaction rolls it back, including a cart created just now.
                return OrderingErrors.CartFull;
            }

            await carts.UpsertItemAsync(cartId, skuId, quantity, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return await GetAsync(customerId, cancellationToken);
    }

    /// <summary>
    /// Removes a SKU from the Customer's cart and returns the updated cart. Removing a line that is not there, or with
    /// no cart at all, is not an error: a double click or a second tab gets the same answer. Unavailable lines can be
    /// removed too.
    /// </summary>
    public async Task<CartResponse> RemoveItemAsync(Guid customerId, Guid skuId, CancellationToken cancellationToken)
    {
        await using (var transaction = await carts.BeginTransactionAsync(cancellationToken))
        {
            if (await carts.LockCartAsync(customerId, cancellationToken) is { } cartId
                && await carts.DeleteItemAsync(cartId, skuId, cancellationToken))
            {
                await carts.TouchCartAsync(cartId, UtcClock.UtcNow(timeProvider), cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        return await GetAsync(customerId, cancellationToken);
    }

    /// <summary>An unavailable line keeps its names and quantity, but has no price, line total or stock status.</summary>
    private static CartLineResponse ToLine(
        CheckoutSku sku, int quantity, IReadOnlyDictionary<Guid, StockStatus> statuses)
    {
        var line = new CartLineResponse(sku.SkuId, sku.SkuCode, sku.ProductName, sku.VariantName, sku.ProductSlug,
            UnitPrice: null, quantity, LineTotal: null, IsAvailable: false, StockStatus: null);
        return sku.IsOrderable
            ? line with
            {
                UnitPrice = sku.Price,
                LineTotal = sku.Price * quantity,
                IsAvailable = true,
                StockStatus = statuses[sku.SkuId],
            }
            : line;
    }
}
