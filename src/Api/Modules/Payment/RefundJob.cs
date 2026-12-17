using Gearnix.Api.Common.Hosting;

namespace Gearnix.Api.Modules.Payment;

/// <summary>Runs <see cref="RefundService"/> every minute, only where a payment gateway exists.</summary>
public sealed class RefundJob(IServiceScopeFactory scopes, TimeProvider timeProvider, ILogger<RefundJob> logger)
    : PeriodicJob(scopes, timeProvider, TimeSpan.FromSeconds(60), logger)
{
    protected override Task RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<RefundService>().RefundDueAsync(cancellationToken);
}
