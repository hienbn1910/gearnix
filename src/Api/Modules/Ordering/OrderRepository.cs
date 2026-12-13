using Gearnix.Api.Data;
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
        // The name is written into the SQL, not sent as a parameter: nextval takes a regclass, and a text parameter does
        // not convert to one. It must stay equal to OrderConfiguration.OrderNumberSequence.
        var values = await dbContext.Database.SqlQuery<long>($"SELECT nextval('order_number_seq') AS \"Value\"")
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
