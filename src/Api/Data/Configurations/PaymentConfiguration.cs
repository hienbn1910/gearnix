using Gearnix.Api.Modules.Payment.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Gearnix.Api.Data.Configurations;

/// <summary>The payments table (Workflow.md §6.4, §6.6). The constraints are the last line of defense.</summary>
public sealed class PaymentConfiguration : IEntityTypeConfiguration<PaymentAttempt>
{
    public const string ProviderTransactionIdUniqueIndex = "ix_payments_provider_transaction_id";

    public void Configure(EntityTypeBuilder<PaymentAttempt> payment)
    {
        payment.ToTable("payments", table =>
        {
            table.HasCheckConstraint(
                "ck_payments_status", "status IN ('Pending', 'Succeeded', 'Failed', 'RefundRequired', 'Refunded')");
            table.HasCheckConstraint("ck_payments_provider", "provider IN ('Mock')");
            table.HasCheckConstraint("ck_payments_amount_positive", "amount > 0");
        });
        payment.Property(p => p.Status).HasConversion<string>();

        // Deduplicates webhooks (W4-02). PostgreSQL treats NULLs as different, so many payments can still wait for one.
        payment.HasIndex(p => p.ProviderTransactionId).IsUnique().HasDatabaseName(ProviderTransactionIdUniqueIndex);
        payment.HasIndex(p => p.OrderId);

        // No foreign key to orders: another module's data is referenced by id only (Workflow.md §5.3).
    }
}
