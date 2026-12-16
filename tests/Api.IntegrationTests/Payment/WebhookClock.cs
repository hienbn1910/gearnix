using System.Threading.Channels;

using Microsoft.Extensions.Time.Testing;

namespace Gearnix.Api.IntegrationTests.Payment;

/// <summary>
/// A clock moved by the test that also tells when the application starts waiting. Moving the clock before the wait has
/// begun would miss it, so a test first waits for the timer and only then moves the clock: no sleeping, no guessing.
/// </summary>
internal sealed class WebhookClock() : FakeTimeProvider(DateTimeOffset.UtcNow)
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly Channel<TimeSpan> _timers = Channel.CreateUnbounded<TimeSpan>();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = base.CreateTimer(callback, state, dueTime, period);
        _timers.Writer.TryWrite(dueTime);
        return timer;
    }

    /// <summary>Waits until something waits for exactly <paramref name="wait"/>, then moves the clock that far.</summary>
    public async Task PassAsync(TimeSpan wait)
    {
        await WaitForTimerAsync(wait);
        Advance(wait);
    }

    public async Task WaitForTimerAsync(TimeSpan wait)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(Patience);
        while (await _timers.Reader.ReadAsync(timeout.Token) != wait)
        {
            // Another timer of the application (e.g. the timeout of a delivery attempt).
        }
    }
}
