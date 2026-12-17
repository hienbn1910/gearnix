namespace Gearnix.Api.Common.Hosting;

/// <summary>
/// A background job that does its work once per interval until the application stops; the first run is one interval after
/// startup. Each run gets its own dependency-injection scope, so its own <c>DbContext</c>. Runs never overlap: a run
/// longer than the interval only delays the next one.
/// </summary>
public abstract class PeriodicJob(
    IServiceScopeFactory scopes, TimeProvider timeProvider, TimeSpan interval, ILogger logger) : BackgroundService
{
    protected abstract Task RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(interval, timeProvider);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await RunOnceAsync(scope.ServiceProvider, stoppingToken);
            }
            // An exception leaving a background service would stop the whole API. The work is still in the database, so
            // the next run continues; only the application stopping ends the job.
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(exception, "{Job} failed; it runs again in {Interval}", GetType().Name, interval);
            }
        }
    }
}
