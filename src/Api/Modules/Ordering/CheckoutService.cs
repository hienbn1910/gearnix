using System.Security.Cryptography;
using System.Text.Json;

using Gearnix.Api.Common.Errors;
using Gearnix.Api.Common.Time;
using Gearnix.Api.Data;
using Gearnix.Api.Data.Configurations;
using Gearnix.Api.Modules.Catalog;
using Gearnix.Api.Modules.Catalog.Dtos;
using Gearnix.Api.Modules.Inventory;
using Gearnix.Api.Modules.Inventory.Dtos;
using Gearnix.Api.Modules.Ordering.Dtos;
using Gearnix.Api.Modules.Ordering.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>
/// Checkout (GLOSSARY.md: Checkout; Workflow.md §7.4–§7.7, §8.1): turns the lines a customer confirmed into one
/// <see cref="OrderStatus.PendingPayment"/> order, with its stock reserved in a single warehouse, its prices snapshotted
/// and those lines removed from the cart, all in one transaction.
/// </summary>
public sealed class CheckoutService(
    OrderRepository orders,
    CartRepository carts,
    ICatalogService catalog,
    IInventoryService inventory,
    IOptions<OrderingOptions> options,
    TimeProvider timeProvider,
    ILogger<CheckoutService> logger)
{
    /// <summary>
    /// Unpaid orders a customer may hold at once (Workflow.md §7.6): without a limit, one user could lock up all stock
    /// with orders they never pay.
    /// </summary>
    public const int MaxPendingOrders = 3;

    public async Task<Result<CheckoutResult>> PlaceOrderAsync(
        Guid customerId, Guid idempotencyKey, CreateOrderRequest request, CancellationToken cancellationToken)
    {
        var checkout = Normalize(idempotencyKey, request);

        // A first, unlocked look: most repeats and refusals end here without opening a transaction. The key comes
        // before the SKUs, so a repeat gets its order even if a SKU was deactivated since.
        if (await CheckKeyAndLimitAsync(customerId, checkout, cancellationToken) is { } early)
        {
            return early;
        }

        // Everything that can be read or computed is done before any transaction opens, to keep it short: reserved stock
        // rows stay locked until commit (Rule.md §3).
        var skus = await catalog.GetSkusForCheckoutAsync(checkout.Items.Select(i => i.SkuId).ToList(), cancellationToken);
        var unavailable = checkout.Items
            .Where(item => !skus.TryGetValue(item.SkuId, out var sku) || !sku.IsOrderable)
            .Select(item => item.SkuId)
            .ToList();
        if (unavailable.Count > 0)
        {
            return OrderingErrors.SkuUnavailable(unavailable);
        }

        var lines = checkout.Items.Select(item => new PricedLine(skus[item.SkuId], item.Quantity)).ToList();

        var candidates = OrderCandidates(
            await inventory.GetCandidateWarehousesAsync(lines.Select(l => l.SkuId).ToList(), cancellationToken),
            checkout.ShippingCity);

        var shortSkuIds = new List<Guid>();
        foreach (var warehouse in candidates)
        {
            AttemptOutcome attempt;
            try
            {
                attempt = await TransactionRetry.RunAsync(
                    ct => TryPlaceInWarehouseAsync(customerId, checkout, lines, warehouse.Id, ct), cancellationToken);
            }
            catch (DbUpdateException exception)
                when (DatabaseFailures.IsUniqueViolation(exception, OrderConfiguration.IdempotencyKeyUniqueIndex))
            {
                // The last line of defense (Workflow.md §7.7): the customer lock makes this unreachable in practice. The
                // failed transaction is already rolled back (disposed), so a new query can read the winner's order.
                orders.ClearTracked();
                var winner = await orders.FindByIdempotencyKeyAsync(customerId, checkout.IdempotencyKey, cancellationToken)
                    ?? throw new InvalidOperationException("The idempotency key was taken by an order that is not there.");
                return Repeat(winner, checkout);
            }

            if (attempt.Final is { } final)
            {
                if (final is { IsSuccess: true, Value: { IsNew: true, Order: var order } })
                {
                    logger.LogInformation(
                        "Order {OrderNumber} ({OrderId}) created by {UserId} in {WarehouseId}",
                        order.OrderNumber, order.Id, customerId, warehouse.Id);
                }

                return final;
            }

            if (attempt.ShortSkuId is { } shortSkuId && !shortSkuIds.Contains(shortSkuId))
            {
                shortSkuIds.Add(shortSkuId);
            }
        }

        // No candidate at all: no warehouse holds every SKU, so the whole order is short.
        var reported = candidates.Count == 0 ? lines.Select(l => l.SkuId).ToList() : shortSkuIds;
        logger.LogInformation(
            "Checkout by {UserId} out of stock after {WarehouseCount} warehouses", customerId, candidates.Count);
        return OrderingErrors.OutOfStock(reported);
    }

    /// <summary>
    /// The answer when the checkout must not go on: the key already has an order (a repeat, or a reused key), or the
    /// customer already holds <see cref="MaxPendingOrders"/> unpaid orders inside their deadline. <c>null</c> to go on.
    /// </summary>
    private async Task<Result<CheckoutResult>?> CheckKeyAndLimitAsync(
        Guid customerId, NormalizedCheckout checkout, CancellationToken cancellationToken)
    {
        if (await orders.FindByIdempotencyKeyAsync(customerId, checkout.IdempotencyKey, cancellationToken) is { } existing)
        {
            return Repeat(existing, checkout);
        }

        var pending = await orders.CountPendingOrdersAsync(customerId, UtcClock.UtcNow(timeProvider), cancellationToken);
        if (pending >= MaxPendingOrders)
        {
            return OrderingErrors.TooManyPendingOrders;
        }

        return null;
    }

    /// <summary>
    /// One attempt in one warehouse, in its own transaction. It first takes the customer's checkout lock, so this
    /// customer's checkouts run one at a time, and repeats the key and limit checks under it: their answer is final when
    /// requests race (Workflow.md §8.1). Then it reserves every line, writes the order and its lines and removes them
    /// from the cart. A short line rolls everything back (disposing the transaction) and is returned, so the next
    /// warehouse can be tried. Run through <see cref="TransactionRetry"/>, so it must start from a clean slate.
    /// </summary>
    private async Task<AttemptOutcome> TryPlaceInWarehouseAsync(
        Guid customerId, NormalizedCheckout checkout, IReadOnlyList<PricedLine> lines, Guid warehouseId,
        CancellationToken cancellationToken)
    {
        orders.ClearTracked();
        await using var transaction = await orders.BeginTransactionAsync(cancellationToken);

        // Lock order for the whole checkout: this customer's lock, then stock items in SkuId order, then the cart, then
        // its lines. Cart writes take only the cart and its lines, so no two writers can wait for each other in a circle.
        await orders.LockCustomerCheckoutsAsync(customerId, cancellationToken);
        if (await CheckKeyAndLimitAsync(customerId, checkout, cancellationToken) is { } decided)
        {
            return new AttemptOutcome(decided, null);
        }

        var orderId = Guid.CreateVersion7();
        var reserved = await inventory.TryReserveAsync(
            orderId, warehouseId, lines.Select(l => new ReservationLine(l.SkuId, l.Quantity)).ToList(),
            cancellationToken);
        if (!reserved.IsReserved)
        {
            return new AttemptOutcome(null, reserved.ShortSkuId);
        }

        var now = UtcClock.UtcNow(timeProvider);
        var orderNumber = OrderNumber.Format(await orders.NextOrderNumberValueAsync(cancellationToken), now);
        var total = lines.Sum(l => l.LineTotal);
        var order = new Order
        {
            Id = orderId,
            OrderNumber = orderNumber,
            CustomerId = customerId,
            Status = OrderStatus.PendingPayment,
            WarehouseId = warehouseId,
            Subtotal = total,
            Total = total,
            IdempotencyKey = checkout.IdempotencyKey,
            RequestHash = checkout.RequestHash,
            ShippingName = checkout.ShippingName,
            ShippingPhone = checkout.ShippingPhone,
            ShippingAddress = checkout.ShippingAddress,
            ShippingCity = checkout.ShippingCity,
            ExpiresAt = now.AddMinutes(options.Value.PaymentTimeoutMinutes),
            CreatedAt = now,
            UpdatedAt = now,
        };
        orders.Add(order, lines.Select(l => l.ToOrderLine(orderId)).ToList());
        await orders.SaveChangesAsync(cancellationToken);

        // The cart is locked before its lines are touched, the same lock order as every cart write (CartRepository).
        if (await carts.LockCartAsync(customerId, cancellationToken) is { } cartId
            && await carts.DeleteItemsAsync(cartId, lines.Select(l => l.SkuId).ToList(), cancellationToken) > 0)
        {
            await carts.TouchCartAsync(cartId, now, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return new AttemptOutcome(new CheckoutResult(ToResponse(order, now), IsNew: true), null);
    }

    /// <summary>
    /// Warehouses in the shipping city first, then by code (Workflow.md §7.4). Cities match ignoring case and the
    /// surrounding spaces, so "hà nội" finds a warehouse in "Hà Nội".
    /// </summary>
    private static List<CandidateWarehouse> OrderCandidates(
        IReadOnlyList<CandidateWarehouse> warehouses, string shippingCity) =>
        warehouses
            .OrderBy(w => string.Equals(w.City.Trim(), shippingCity, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(w => w.Code, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// The answer to a key that already has an order (Workflow.md §7.7): the same request gets that order, with its
    /// current values and <c>200</c>; a different request reusing the key is refused.
    /// </summary>
    private Result<CheckoutResult> Repeat(ExistingOrder existing, NormalizedCheckout checkout) =>
        existing.RequestHash == checkout.RequestHash
            ? new CheckoutResult(
                new OrderCreatedResponse(existing.Id, existing.OrderNumber, existing.Status, existing.Total,
                    existing.ExpiresAt, UtcClock.UtcNow(timeProvider)),
                IsNew: false)
            : OrderingErrors.IdempotencyKeyReused;

    private static OrderCreatedResponse ToResponse(Order order, DateTimeOffset now) =>
        new(order.Id, order.OrderNumber, order.Status, order.Total, order.ExpiresAt, now);

    /// <summary>
    /// The request in one canonical form: lines sorted by SKU id, shipping details trimmed, the key as a lower-case UUID. Its
    /// SHA-256 tells a repeat of the same checkout from a different request that reuses the key (Workflow.md §7.7).
    /// </summary>
    private static NormalizedCheckout Normalize(Guid idempotencyKey, CreateOrderRequest request)
    {
        var items = request.Items
            .Select(i => new NormalizedItem(i.SkuId, i.Quantity))
            .OrderBy(i => i.SkuId)
            .ToList();
        var shipping = (
            Name: request.ShippingName.Trim(),
            Phone: request.ShippingPhone.Trim(),
            Address: request.ShippingAddress.Trim(),
            City: request.ShippingCity.Trim());

        var canonical = JsonSerializer.SerializeToUtf8Bytes(new
        {
            items = items.Select(i => new { skuId = i.SkuId, quantity = i.Quantity }),
            shippingName = shipping.Name,
            shippingPhone = shipping.Phone,
            shippingAddress = shipping.Address,
            shippingCity = shipping.City,
        });
        var hash = Convert.ToHexStringLower(SHA256.HashData(canonical));

        return new NormalizedCheckout(
            idempotencyKey.ToString("D"), hash, items,
            shipping.Name, shipping.Phone, shipping.Address, shipping.City);
    }

    private sealed record NormalizedItem(Guid SkuId, int Quantity);

    private sealed record NormalizedCheckout(
        string IdempotencyKey,
        string RequestHash,
        IReadOnlyList<NormalizedItem> Items,
        string ShippingName,
        string ShippingPhone,
        string ShippingAddress,
        string ShippingCity);

    /// <summary>A confirmed line with the SKU as Catalog shows it now: its price and names are snapshotted (§7.5).</summary>
    private sealed record PricedLine(CheckoutSku Sku, int Quantity)
    {
        public Guid SkuId => Sku.SkuId;

        public decimal LineTotal => Sku.Price * Quantity;

        public OrderLine ToOrderLine(Guid orderId) => new()
        {
            Id = Guid.CreateVersion7(),
            OrderId = orderId,
            SkuId = Sku.SkuId,
            ProductNameSnapshot = Sku.ProductName,
            VariantNameSnapshot = Sku.VariantName,
            SkuCodeSnapshot = Sku.SkuCode,
            UnitPrice = Sku.Price,
            Quantity = Quantity,
            LineTotal = LineTotal,
        };
    }

    /// <summary>
    /// Either the final answer (a new order, a repeat, or a refusal decided under the lock), or the first SKU the
    /// warehouse was short of, so the next warehouse is tried.
    /// </summary>
    private sealed record AttemptOutcome(Result<CheckoutResult>? Final, Guid? ShortSkuId);
}
