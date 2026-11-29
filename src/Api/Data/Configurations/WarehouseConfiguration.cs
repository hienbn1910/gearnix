using Gearnix.Api.Modules.Inventory.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gearnix.Api.Data.Configurations;

public sealed class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    /// <summary>Name of the unique index on warehouse codes; a violation of it means "warehouse code taken".</summary>
    public const string CodeUniqueIndex = "ix_warehouses_code";

    public void Configure(EntityTypeBuilder<Warehouse> warehouse)
    {
        warehouse.ToTable("warehouses");
        warehouse.HasIndex(w => w.Code).IsUnique().HasDatabaseName(CodeUniqueIndex);
    }
}
