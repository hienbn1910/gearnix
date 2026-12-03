using Gearnix.Api.Modules.Catalog.Entities;
using Gearnix.Api.Modules.Ordering.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gearnix.Api.Data.Configurations;

/// <summary>
/// The cart_items table (Workflow.md §6.3). The constraints are the last line of defense: the API validates the
/// quantity first, so a violation at runtime is a bug.
/// </summary>
public sealed class CartItemConfiguration : IEntityTypeConfiguration<CartItem>
{
    public void Configure(EntityTypeBuilder<CartItem> item)
    {
        item.ToTable("cart_items", table =>
            table.HasCheckConstraint("ck_cart_items_quantity_between_1_and_5", "quantity BETWEEN 1 AND 5"));

        // A SKU appears at most once per cart.
        item.HasKey(i => new { i.CartId, i.SkuId });

        item.HasOne<Cart>().WithMany().HasForeignKey(i => i.CartId).OnDelete(DeleteBehavior.Cascade);

        // Database-level only: no navigation property across modules (Rule.md §2). SKUs are never deleted.
        item.HasOne<Sku>().WithMany().HasForeignKey(i => i.SkuId).OnDelete(DeleteBehavior.Restrict);
    }
}
