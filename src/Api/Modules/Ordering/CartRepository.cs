using Gearnix.Api.Data;
using Gearnix.Api.Modules.Ordering.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>Database work for carts and cart lines; no business rules here.</summary>
public sealed class CartRepository(AppDbContext dbContext)
{
    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken) =>
        dbContext.Database.BeginTransactionAsync(cancellationToken);

    /// <summary>The lines of the Customer's cart; empty when the Customer has no cart.</summary>
    public async Task<IReadOnlyList<CartItem>> GetItemsAsync(Guid customerId, CancellationToken cancellationToken) =>
        await dbContext.CartItems.AsNoTracking()
            .Join(dbContext.Carts.Where(c => c.CustomerId == customerId), i => i.CartId, c => c.Id, (i, _) => i)
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Returns the id of the Customer's cart, creating the cart if it does not exist, and sets its UpdatedAt, in
    /// <b>one</b> atomic statement ("upsert").
    /// <para>
    /// The statement locks the cart's row until the transaction ends, so the Customer's other writes wait for this one:
    /// changes to one cart happen one after another. Two first writes racing to create the cart are settled by
    /// <c>ON CONFLICT</c> on the unique customer id: exactly one cart is created and the other write waits, then uses it.
    /// </para>
    /// </summary>
    public async Task<Guid> UpsertCartAsync(Guid customerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Interpolated values become SQL parameters (Rule.md §5). ToListAsync, not SingleAsync: EF Core would wrap the
        // statement in a SELECT, and PostgreSQL does not allow INSERT inside a sub-query.
        var ids = await dbContext.Database.SqlQuery<Guid>(
            $"""
            INSERT INTO carts (id, customer_id, updated_at)
            VALUES ({Guid.CreateVersion7()}, {customerId}, {now})
            ON CONFLICT (customer_id) DO UPDATE SET updated_at = EXCLUDED.updated_at
            RETURNING id AS "Value"
            """).ToListAsync(cancellationToken);
        return ids.Single();
    }

    /// <summary>The number of lines in the cart for SKUs other than <paramref name="skuId"/>.</summary>
    public Task<int> CountOtherLinesAsync(Guid cartId, Guid skuId, CancellationToken cancellationToken) =>
        dbContext.CartItems.CountAsync(i => i.CartId == cartId && i.SkuId != skuId, cancellationToken);

    /// <summary>Sets the quantity of the SKU's line in the cart, creating the line if it does not exist.</summary>
    public Task UpsertItemAsync(Guid cartId, Guid skuId, int quantity, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO cart_items (cart_id, sku_id, quantity)
            VALUES ({cartId}, {skuId}, {quantity})
            ON CONFLICT (cart_id, sku_id) DO UPDATE SET quantity = EXCLUDED.quantity
            """, cancellationToken);

    /// <summary>
    /// The id of the Customer's cart, with its row locked until the transaction ends; <c>null</c> when the Customer has
    /// no cart. Locking the cart first, like <see cref="UpsertCartAsync"/>, keeps one lock order (cart, then line) for
    /// every write, so two writes to the same cart wait for each other instead of deadlocking. Any later write that
    /// touches cart lines, such as removing the ordered lines at checkout (W3-03), must lock the cart first too.
    /// </summary>
    public async Task<Guid?> LockCartAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var ids = await dbContext.Database.SqlQuery<Guid>(
            $"SELECT id AS \"Value\" FROM carts WHERE customer_id = {customerId} FOR UPDATE")
            .ToListAsync(cancellationToken);
        return ids.Count == 0 ? null : ids[0];
    }

    /// <summary>Removes the SKU's line from the cart; returns whether there was one.</summary>
    public async Task<bool> DeleteItemAsync(Guid cartId, Guid skuId, CancellationToken cancellationToken) =>
        await dbContext.CartItems
            .Where(i => i.CartId == cartId && i.SkuId == skuId)
            .ExecuteDeleteAsync(cancellationToken) > 0;

    /// <summary>Removes the lines of the given SKUs from the cart, in one statement; SKUs not in the cart are ignored.</summary>
    public Task<int> DeleteItemsAsync(Guid cartId, IReadOnlyCollection<Guid> skuIds, CancellationToken cancellationToken) =>
        dbContext.CartItems
            .Where(i => i.CartId == cartId && skuIds.Contains(i.SkuId))
            .ExecuteDeleteAsync(cancellationToken);

    public Task TouchCartAsync(Guid cartId, DateTimeOffset now, CancellationToken cancellationToken) =>
        dbContext.Carts
            .Where(c => c.Id == cartId)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.UpdatedAt, now), cancellationToken);
}
