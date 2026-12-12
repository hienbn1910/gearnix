using Gearnix.Api.Modules.Inventory.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gearnix.Api.Data.Configurations;

/// <summary>The stock_reservations table (Workflow.md §6.2, §6.6).</summary>
public sealed class StockReservationConfiguration : IEntityTypeConfiguration<StockReservation>
{
    public void Configure(EntityTypeBuilder<StockReservation> reservation)
    {
        reservation.ToTable("stock_reservations", table =>
        {
            table.HasCheckConstraint("ck_stock_reservations_quantity_positive", "quantity > 0");
            table.HasCheckConstraint(
                "ck_stock_reservations_status", "status IN ('Active', 'Committed', 'Released', 'Shipped')");
        });
        reservation.Property(r => r.Status).HasConversion<string>();

        // A SKU appears once per order. The index starts with order_id, so it also serves Release, Commit and Ship,
        // which find an order's reservations; no separate (order_id) index is needed.
        reservation.HasIndex(r => new { r.OrderId, r.SkuId }).IsUnique();

        // The foreign key (sku_id, warehouse_id) → stock_items (sku_id, warehouse_id) is written in SQL in the
        // AddStockReservations migration, for the same reason as on stock_movements (see StockMovementConfiguration).
        // There is no foreign key to orders: Inventory never depends on Ordering (Workflow.md §5.3).
    }
}
