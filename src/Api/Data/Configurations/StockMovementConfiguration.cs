using Gearnix.Api.Modules.Inventory.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gearnix.Api.Data.Configurations;

/// <summary>The stock ledger table (Workflow.md §6.2, §6.6).</summary>
public sealed class StockMovementConfiguration : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> movement)
    {
        movement.ToTable("stock_movements", table =>
        {
            table.HasCheckConstraint("ck_stock_movements_quantity_delta_non_zero", "quantity_delta <> 0");
            table.HasCheckConstraint("ck_stock_movements_on_hand_after_non_negative", "on_hand_after >= 0");
            table.HasCheckConstraint(
                "ck_stock_movements_type", "type IN ('Receipt', 'Shipment', 'Adjustment')");
        });
        movement.Property(m => m.Type).HasConversion<string>();

        // The ledger page reads one stock item's movements in time order, with keyset pagination (W2-05).
        movement.HasIndex(m => new { m.SkuId, m.WarehouseId, m.CreatedAt, m.Id });

        // Two rules live in SQL in the AddStockMovements migration, because EF Core cannot describe them:
        // - the foreign key (sku_id, warehouse_id) → stock_items (sku_id, warehouse_id). EF Core would need that pair
        //   as an alternate key, which would rename stock_items' unique index (W2-02);
        // - the append-only trigger, which refuses UPDATE, DELETE and TRUNCATE on this table (ADR 0002).
    }
}
