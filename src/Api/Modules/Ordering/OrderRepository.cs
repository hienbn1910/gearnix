using Gearnix.Api.Data;
using Gearnix.Api.Data.Configurations;
using Gearnix.Api.Modules.Ordering.Dtos;
using Gearnix.Api.Modules.Ordering.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>Database work for orders and order lines; no business rules here.</summary>
public sealed class OrderRepository(AppDbContext dbContext)
{
    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken) =>
        dbContext.Database.BeginTransactionAsync(cancellationToken);

    /// <summary>
    /// Takes the customer's checkout lock: a PostgreSQL advisory lock (a lock on a number the application chooses) held
    /// until the transaction ends. Another checkout of the same customer waits here; other customers' checkouts use other
    /// numbers and never wait. The number is a hash of the customer id: two customers sharing one only wait longer.
    /// </summary>
    public Task LockCustomerCheckoutsAsync(Guid customerId, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({"checkout:" + customerId}, 0))", cancellationToken);

    /// <summary>
    /// The customer's order placed with this idempotency key, or <c>null</c>; one indexed lookup on the unique
    /// (customer_id, idempotency_key) index.
    /// </summary>
    public Task<ExistingOrder?> FindByIdempotencyKeyAsync(
        Guid customerId, string idempotencyKey, CancellationToken cancellationToken) =>
        dbContext.Orders.AsNoTracking()
            .Where(o => o.CustomerId == customerId && o.IdempotencyKey == idempotencyKey)
            .Select(o => new ExistingOrder(o.Id, o.OrderNumber, o.Status, o.Total, o.ExpiresAt, o.RequestHash))
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>
    /// One page of the customer's orders, newest first; the (customer_id, created_at DESC) index serves the query. The id
    /// breaks ties between equal creation times, so the order is stable across pages.
    /// </summary>
    public async Task<(IReadOnlyList<OrderSummaryResponse> Items, int TotalCount)> ListOwnPageAsync(
        Guid customerId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = dbContext.Orders.AsNoTracking().Where(o => o.CustomerId == customerId);
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(o => o.CreatedAt)
            .ThenByDescending(o => o.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(o => new OrderSummaryResponse(o.Id, o.OrderNumber, o.Status, o.Total,
                dbContext.OrderLines.Count(l => l.OrderId == o.Id), o.CreatedAt, o.ExpiresAt))
            .ToListAsync(cancellationToken);
        return (items, totalCount);
    }

    /// <summary>
    /// One page of all customers' orders in this status, by creation time; the (status, created_at) index serves both
    /// directions. The id breaks ties, as in <see cref="ListOwnPageAsync"/>. For staff only.
    /// </summary>
    public async Task<(IReadOnlyList<OrderView> Items, int TotalCount)> ListPageAsync(
        OrderStatus status, bool oldestFirst, int page, int pageSize, CancellationToken cancellationToken)
    {
        var query = dbContext.Orders.AsNoTracking().Where(o => o.Status == status);
        var totalCount = await query.CountAsync(cancellationToken);
        var sorted = oldestFirst
            ? query.OrderBy(o => o.CreatedAt).ThenBy(o => o.Id)
            : query.OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id);
        var items = await sorted
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(o => new OrderView(o.Id, o.OrderNumber, o.Status, o.CustomerId, o.WarehouseId,
                dbContext.OrderLines.Count(l => l.OrderId == o.Id), o.Total, o.CreatedAt))
            .ToListAsync(cancellationToken);
        return (items, totalCount);
    }

    /// <summary>
    /// The order with this id if it belongs to <paramref name="customerId"/>, else <c>null</c>: ownership is part of the
    /// query, so another customer's order is never loaded. One SQL statement, lines included; <c>ServerNow</c> is left
    /// for the caller to set.
    /// </summary>
    public Task<OrderDetailResponse?> FindOwnDetailAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken) =>
        dbContext.Orders.AsNoTracking()
            .Where(o => o.Id == orderId && o.CustomerId == customerId)
            .Select(o => new OrderDetailResponse(
                o.Id, o.OrderNumber, o.Status, o.Subtotal, o.Total, o.CreatedAt, o.ExpiresAt, default,
                o.ShippingName, o.ShippingPhone, o.ShippingAddress, o.ShippingCity,
                dbContext.OrderLines
                    .Where(l => l.OrderId == o.Id)
                    .OrderBy(l => l.ProductNameSnapshot)
                    .ThenBy(l => l.VariantNameSnapshot)
                    .ThenBy(l => l.SkuCodeSnapshot) // two lines may share both names; codes differ
                    .Select(l => new OrderLineResponse(l.SkuId, l.SkuCodeSnapshot, l.ProductNameSnapshot,
                        l.VariantNameSnapshot, l.UnitPrice, l.Quantity, l.LineTotal))
                    .ToList()))
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>
    /// The order with this id, whoever owns it, or <c>null</c>: for staff only. One SQL statement, lines included, in the
    /// order of <see cref="FindOwnDetailAsync"/>.
    /// </summary>
    public Task<OrderDetailView?> FindDetailAsync(Guid orderId, CancellationToken cancellationToken) =>
        dbContext.Orders.AsNoTracking()
            .Where(o => o.Id == orderId)
            .Select(o => new OrderDetailView(
                o.Id, o.OrderNumber, o.Status, o.CustomerId, o.WarehouseId, o.Subtotal, o.Total,
                o.ShippingName, o.ShippingPhone, o.ShippingAddress, o.ShippingCity,
                o.CreatedAt, o.ExpiresAt, o.PaidAt, o.ShippedAt, o.CompletedAt, o.CancelledAt, o.ExpiredAt,
                dbContext.OrderLines
                    .Where(l => l.OrderId == o.Id)
                    .OrderBy(l => l.ProductNameSnapshot)
                    .ThenBy(l => l.VariantNameSnapshot)
                    .ThenBy(l => l.SkuCodeSnapshot)
                    .Select(l => new OrderLineResponse(l.SkuId, l.SkuCodeSnapshot, l.ProductNameSnapshot,
                        l.VariantNameSnapshot, l.UnitPrice, l.Quantity, l.LineTotal))
                    .ToList()))
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Cancels the order if it belongs to the customer and is still <see cref="OrderStatus.PendingPayment"/>; returns
    /// whether it did. One conditional UPDATE (Workflow.md §7.3): of several competing status changes exactly one
    /// matches the row, and the others wait for it and then change nothing.
    /// </summary>
    public async Task<bool> TryCancelOwnAsync(
        Guid customerId, Guid orderId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await dbContext.Orders
            .Where(o => o.Id == orderId && o.CustomerId == customerId && o.Status == OrderStatus.PendingPayment)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(o => o.Status, OrderStatus.Cancelled)
                    .SetProperty(o => o.CancelledAt, now)
                    .SetProperty(o => o.UpdatedAt, now),
                cancellationToken) == 1;

    /// <summary>What decides whether the customer's order can be paid, or <c>null</c> when it is not theirs.</summary>
    public Task<OrderPaymentState?> FindOwnPaymentStateAsync(
        Guid customerId, Guid orderId, CancellationToken cancellationToken) =>
        dbContext.Orders.AsNoTracking()
            .Where(o => o.Id == orderId && o.CustomerId == customerId)
            .Select(o => new OrderPaymentState(o.Status, o.Total, o.ExpiresAt))
            .SingleOrDefaultAsync(cancellationToken);

    public bool HasOpenTransaction => dbContext.Database.CurrentTransaction is not null;

    /// <summary>
    /// Marks the order paid if it is still <see cref="OrderStatus.PendingPayment"/>; returns whether it did. One conditional
    /// UPDATE, like <see cref="TryCancelOwnAsync"/>: payment, cancellation and expiry can never both succeed.
    /// </summary>
    public async Task<bool> TryMarkPaidAsync(Guid orderId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await dbContext.Orders
            .Where(o => o.Id == orderId && o.Status == OrderStatus.PendingPayment)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(o => o.Status, OrderStatus.Paid)
                    .SetProperty(o => o.PaidAt, now)
                    .SetProperty(o => o.UpdatedAt, now),
                cancellationToken) == 1;

    /// <summary>
    /// Up to <paramref name="count"/> unpaid orders whose payment deadline was before <paramref name="now"/>, in id order,
    /// starting after <paramref name="afterId"/>: passing the last id of a batch gives the next one.
    /// </summary>
    public Task<List<Guid>> ListOverdueIdsAsync(
        DateTimeOffset now, Guid afterId, int count, CancellationToken cancellationToken) =>
        dbContext.Orders.AsNoTracking()
            .Where(o => o.Status == OrderStatus.PendingPayment && o.ExpiresAt < now && o.Id > afterId)
            .OrderBy(o => o.Id)
            .Select(o => o.Id)
            .Take(count)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Expires the order if it is still <see cref="OrderStatus.PendingPayment"/>; returns whether it did. One conditional
    /// UPDATE, like <see cref="TryMarkPaidAsync"/>.
    /// </summary>
    public async Task<bool> TryExpireAsync(Guid orderId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await dbContext.Orders
            .Where(o => o.Id == orderId && o.Status == OrderStatus.PendingPayment)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(o => o.Status, OrderStatus.Expired)
                    .SetProperty(o => o.ExpiredAt, now)
                    .SetProperty(o => o.UpdatedAt, now),
                cancellationToken) == 1;

    /// <summary>
    /// Marks the order shipped if it is <see cref="OrderStatus.Paid"/>; returns whether it did. One conditional UPDATE, like
    /// <see cref="TryMarkPaidAsync"/>: of several staff members shipping the same order exactly one succeeds.
    /// </summary>
    public async Task<bool> TryShipAsync(Guid orderId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await dbContext.Orders
            .Where(o => o.Id == orderId && o.Status == OrderStatus.Paid)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(o => o.Status, OrderStatus.Shipped)
                    .SetProperty(o => o.ShippedAt, now)
                    .SetProperty(o => o.UpdatedAt, now),
                cancellationToken) == 1;

    /// <summary>Marks the order completed if it is <see cref="OrderStatus.Shipped"/>; returns whether it did.</summary>
    public async Task<bool> TryCompleteAsync(Guid orderId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await dbContext.Orders
            .Where(o => o.Id == orderId && o.Status == OrderStatus.Shipped)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(o => o.Status, OrderStatus.Completed)
                    .SetProperty(o => o.CompletedAt, now)
                    .SetProperty(o => o.UpdatedAt, now),
                cancellationToken) == 1;

    /// <summary>Whether the order exists, whoever owns it: for staff only.</summary>
    public Task<bool> ExistsAsync(Guid orderId, CancellationToken cancellationToken) =>
        dbContext.Orders.AnyAsync(o => o.Id == orderId, cancellationToken);

    /// <summary>Whether the order exists and belongs to the customer, whatever its status.</summary>
    public Task<bool> OwnsAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken) =>
        dbContext.Orders.AnyAsync(o => o.Id == orderId && o.CustomerId == customerId, cancellationToken);

    /// <summary>
    /// How many of the customer's orders are <see cref="OrderStatus.PendingPayment"/> with a payment deadline after
    /// <paramref name="now"/>. An order past its deadline that the expiry job has not reached yet is not counted.
    /// </summary>
    public Task<int> CountPendingOrdersAsync(Guid customerId, DateTimeOffset now, CancellationToken cancellationToken) =>
        dbContext.Orders.CountAsync(
            o => o.CustomerId == customerId && o.Status == OrderStatus.PendingPayment && o.ExpiresAt > now,
            cancellationToken);

    /// <summary>The next value of the order-number sequence; safe under concurrency, never reused (gaps allowed).</summary>
    public async Task<long> NextOrderNumberValueAsync(CancellationToken cancellationToken)
    {
        // nextval takes a regclass: the name goes as a text parameter and is cast to one.
        var values = await dbContext.Database
            .SqlQuery<long>($"SELECT nextval({OrderConfiguration.OrderNumberSequence}::regclass) AS \"Value\"")
            .ToListAsync(cancellationToken);
        return values.Single();
    }

    /// <summary>Stages a new order with its lines; they are written by <see cref="SaveChangesAsync"/>.</summary>
    public void Add(Order order, IReadOnlyCollection<OrderLine> lines)
    {
        dbContext.Orders.Add(order);
        dbContext.OrderLines.AddRange(lines);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => dbContext.SaveChangesAsync(cancellationToken);

    /// <summary>
    /// Forgets everything tracked, so a new attempt (another warehouse, or a retry after a deadlock) starts clean and
    /// never saves what a rolled-back attempt staged.
    /// </summary>
    public void ClearTracked() => dbContext.ChangeTracker.Clear();
}
