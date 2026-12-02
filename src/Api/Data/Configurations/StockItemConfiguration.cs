using Gearnix.Api.Modules.Catalog.Entities;
using Gearnix.Api.Modules.Inventory.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gearnix.Api.Data.Configurations;

/// <summary>
/// The stock_items table and its constraints (Workflow.md §6.2, §6.6). The constraints are the last line of defense:
/// application code must never rely on them, and a violation at runtime is a bug.
/// </summary>
public sealed class StockItemConfiguration : IEntityTypeConfiguration<StockItem>
{
    /// <summary>One stock item per SKU and warehouse; it also serves lookups by SKU (reservation, stock status).</summary>
    private const string SkuWarehouseUniqueIndex = "ix_stock_items_sku_id_warehouse_id";

    /// <summary>A violation of this key means the SKU does not exist (ADR 0010: Inventory never asks Catalog).</summary>
    public const string SkuForeignKey = "fk_stock_items_skus_sku_id";

    private const string OnHandNonNegativeCheck = "ck_stock_items_on_hand_non_negative";
    private const string ReservedNonNegativeCheck = "ck_stock_items_reserved_non_negative";

    /// <summary>The core promise: never more units promised to orders than are on hand.</summary>
    private const string ReservedWithinOnHandCheck = "ck_stock_items_reserved_within_on_hand";

    public void Configure(EntityTypeBuilder<StockItem> stockItem)
    {
        stockItem.ToTable("stock_items", table =>
        {
            table.HasCheckConstraint(OnHandNonNegativeCheck, "on_hand >= 0");
            table.HasCheckConstraint(ReservedNonNegativeCheck, "reserved >= 0");
            table.HasCheckConstraint(ReservedWithinOnHandCheck, "reserved <= on_hand");
        });

        stockItem.HasIndex(s => new { s.SkuId, s.WarehouseId }).IsUnique().HasDatabaseName(SkuWarehouseUniqueIndex);
        stockItem.HasIndex(s => s.WarehouseId); // stock overview per warehouse (Workflow.md §6.6)

        // Database-level only: no navigation properties across modules (Rule.md §2). Inventory → Catalog exists as
        // this foreign key and nothing more (Workflow.md §5.3). SKUs and warehouses are never deleted; Restrict
        // makes sure a stock item, even an empty one, never loses its subject.
        stockItem.HasOne<Sku>().WithMany().HasForeignKey(s => s.SkuId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName(SkuForeignKey);
        stockItem.HasOne<Warehouse>().WithMany().HasForeignKey(s => s.WarehouseId)
            .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_stock_items_warehouses_warehouse_id");
    }
}
