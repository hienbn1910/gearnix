using Gearnix.Api.Data;
using Gearnix.Api.Modules.Ordering.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>Database work for orders and order lines; no business rules here.</summary>
public sealed class OrderRepository(AppDbContext dbContext)
{
    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken) =>
        dbContext.Database.BeginTransactionAsync(cancellationToken);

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
