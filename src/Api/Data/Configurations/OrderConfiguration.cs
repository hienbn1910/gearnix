using Gearnix.Api.Modules.Ordering.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gearnix.Api.Data.Configurations;

/// <summary>
/// The orders table and the order-number sequence (Workflow.md §6.3, §6.6). The constraints are the last line of
/// defense: checkout computes and validates everything first, so a violation at runtime is a bug.
/// </summary>
public sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    /// <summary>One order per customer and idempotency key (Workflow.md §7.7).</summary>
    public const string IdempotencyKeyUniqueIndex = "ix_orders_customer_id_idempotency_key";

    /// <summary>Safe under concurrency; never reset, gaps allowed (Workflow.md §6.6).</summary>
    public const string OrderNumberSequence = "order_number_seq";

    public void Configure(EntityTypeBuilder<Order> order)
    {
        order.ToTable("orders", table =>
        {
            table.HasCheckConstraint(
                "ck_orders_status",
                "status IN ('PendingPayment', 'Paid', 'Shipped', 'Completed', 'Cancelled', 'Expired')");
            table.HasCheckConstraint("ck_orders_subtotal_positive", "subtotal > 0");
            table.HasCheckConstraint("ck_orders_total_equals_subtotal", "total = subtotal");
        });
        order.Property(o => o.Status).HasConversion<string>();

        order.HasIndex(o => o.OrderNumber).IsUnique();
        order.HasIndex(o => new { o.CustomerId, o.IdempotencyKey }).IsUnique()
            .HasDatabaseName(IdempotencyKeyUniqueIndex);

        // My orders, newest first (W3-04); the pending-order count at checkout also starts with customer_id.
        order.HasIndex(o => new { o.CustomerId, o.CreatedAt }).IsDescending(false, true);

        // Admin order list filtered by status (W4-04).
        order.HasIndex(o => new { o.Status, o.CreatedAt });

        // The expiry job looks only at unpaid orders (W4-03).
        order.HasIndex(o => o.ExpiresAt).HasFilter("status = 'PendingPayment'");

        // No foreign keys to users, warehouses or SKUs: other modules' data is referenced by id only (Workflow.md
        // §5.3), and the order keeps its own snapshot of what was bought.
    }
}
