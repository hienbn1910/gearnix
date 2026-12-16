using Gearnix.Api.Data;
using Gearnix.Api.Modules.Payment.Entities;

namespace Gearnix.Api.Modules.Payment;

/// <summary>Database work for payments; no business rules here.</summary>
public sealed class PaymentRepository(AppDbContext dbContext)
{
    public Task AddAsync(PaymentAttempt payment, CancellationToken cancellationToken)
    {
        dbContext.Payments.Add(payment);
        return dbContext.SaveChangesAsync(cancellationToken);
    }
}
