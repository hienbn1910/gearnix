using Gearnix.Api.Data;
using Gearnix.Api.Modules.Payment.Dtos;
using Gearnix.Api.Modules.Payment.Entities;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Gearnix.Api.Modules.Payment;

/// <summary>Database work for payments; no business rules here.</summary>
public sealed class PaymentRepository(AppDbContext dbContext)
{
    public Task<IDbContextTransaction> BeginTransactionAsync(CancellationToken cancellationToken) =>
        dbContext.Database.BeginTransactionAsync(cancellationToken);

    public Task AddAsync(PaymentAttempt payment, CancellationToken cancellationToken)
    {
        dbContext.Payments.Add(payment);
        return dbContext.SaveChangesAsync(cancellationToken);
    }

    public Task<StartedPayment?> FindStartedAsync(Guid paymentId, CancellationToken cancellationToken) =>
        dbContext.Payments.AsNoTracking()
            .Where(p => p.Id == paymentId)
            .Select(p => new StartedPayment(p.OrderId, p.Amount))
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Gives a <see cref="PaymentStatus.Pending"/> payment its outcome and the provider's transaction id; returns whether
    /// it did. One conditional UPDATE: of several webhooks for the same payment exactly one matches the row, and the others
    /// wait for it and then change nothing.
    /// </summary>
    public async Task<bool> TrySettleAsync(
        Guid paymentId,
        PaymentStatus outcome,
        string providerTransactionId,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        await dbContext.Payments
            .Where(p => p.Id == paymentId && p.Status == PaymentStatus.Pending)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(p => p.Status, outcome)
                    .SetProperty(p => p.ProviderTransactionId, providerTransactionId)
                    .SetProperty(p => p.UpdatedAt, now),
                cancellationToken) == 1;
}
