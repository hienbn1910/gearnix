using Gearnix.Api.Modules.Ordering.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gearnix.Api.Data.Configurations;

/// <summary>The carts table (Workflow.md §6.3).</summary>
public sealed class CartConfiguration : IEntityTypeConfiguration<Cart>
{
    /// <summary>One cart per Customer; it also serves the lookup of a Customer's cart.</summary>
    public const string CustomerUniqueIndex = "ix_carts_customer_id";

    public void Configure(EntityTypeBuilder<Cart> cart)
    {
        cart.ToTable("carts");

        // No foreign key to the users table: the customer id comes from the signed-in principal, and users are never
        // deleted. The stock ledger's CreatedBy follows the same rule.
        cart.HasIndex(c => c.CustomerId).IsUnique().HasDatabaseName(CustomerUniqueIndex);
    }
}
