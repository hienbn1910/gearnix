using Gearnix.Api.Common.Hosting;

using Microsoft.Extensions.Options;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>
/// Runs <see cref="OrderExpiryService"/> on its schedule. Safe on several instances at once: each order is expired by one
/// conditional update (Workflow.md §7.8).
/// </summary>
public sealed class OrderExpiryJob(
    IServiceScopeFactory scopes, TimeProvider timeProvider, IOptions<OrderingOptions> options, ILogger<OrderExpiryJob> logger)
    : PeriodicJob(scopes, timeProvider, TimeSpan.FromSeconds(options.Value.ExpiryIntervalSeconds), logger)
{
    protected override Task RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<OrderExpiryService>().ExpireOverdueAsync(cancellationToken);
}
