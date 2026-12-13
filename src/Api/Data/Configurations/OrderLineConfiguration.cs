using Gearnix.Api.Modules.Ordering.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gearnix.Api.Data.Configurations;

/// <summary>The order_lines table (Workflow.md §6.3, §6.6).</summary>
public sealed class OrderLineConfiguration : IEntityTypeConfiguration<OrderLine>
{
    public void Configure(EntityTypeBuilder<OrderLine> line)
    {
        line.ToTable("order_lines", table =>
        {
            table.HasCheckConstraint("ck_order_lines_quantity_between_1_and_5", "quantity BETWEEN 1 AND 5");
            table.HasCheckConstraint("ck_order_lines_unit_price_not_negative", "unit_price >= 0");
            table.HasCheckConstraint("ck_order_lines_line_total", "line_total = unit_price * quantity");
        });

        // Orders are never deleted, so a line can never lose its order.
        line.HasOne<Order>().WithMany().HasForeignKey(l => l.OrderId).OnDelete(DeleteBehavior.Restrict);

        // A SKU appears once per order. The index starts with order_id, so it also serves the order detail; no
        // separate (order_id) index is needed.
        line.HasIndex(l => new { l.OrderId, l.SkuId }).IsUnique();
    }
}
