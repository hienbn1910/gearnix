using System.Threading.Channels;

using Gearnix.Api.Common.Hosting;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Gearnix.Api.UnitTests.Common;

public sealed class PeriodicJobTests
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(60);

    private readonly SignallingClock _clock = new();
    private readonly Channel<int> _runs = Channel.CreateUnbounded<int>();

    [Fact]
    public async Task ExecuteAsync_EachInterval_RunsOnceInAScopeOfItsOwn()
    {
        using var job = await StartAsync(_ => { });

        _clock.Advance(Interval - TimeSpan.FromSeconds(1));
        Assert.False(_runs.Reader.TryRead(out _));
        _clock.Advance(TimeSpan.FromSeconds(1));
        var first = await NextRunAsync();
        _clock.Advance(Interval);
        var second = await NextRunAsync();

        Assert.NotEqual(first, second); // the scoped service of each run is a new one
        await job.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task ExecuteAsync_ARunFails_TheNextOneStillHappens()
    {
        var failures = 1;
        using var job = await StartAsync(_ =>
        {
            if (failures-- > 0)
            {
                throw new InvalidOperationException("database unavailable");
            }
        });

        _clock.Advance(Interval);
        await NextRunAsync();
        _clock.Advance(Interval);
        await NextRunAsync();

        Assert.False(job.ExecuteTask!.IsCompleted); // set by StartAsync
        await job.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task StopAsync_WhileWaiting_EndsTheJob()
    {
        using var job = await StartAsync(_ => { });

        await job.StopAsync(CancellationToken.None);

        Assert.True(job.ExecuteTask!.IsCompleted); // set by StartAsync
    }

    private async Task<TestJob> StartAsync(Action<int> run)
    {
        var services = new ServiceCollection().AddScoped<ScopeMarker>().BuildServiceProvider();
        var job = new TestJob(services.GetRequiredService<IServiceScopeFactory>(), _clock, marker =>
        {
            _runs.Writer.TryWrite(marker);
            run(marker);
        });
        await job.StartAsync(CancellationToken.None);
        await _clock.TimerCreated.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        return job;
    }

    private async Task<int> NextRunAsync() =>
        await _runs.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask()
            .WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);

    private sealed class TestJob(IServiceScopeFactory scopes, TimeProvider clock, Action<int> run)
        : PeriodicJob(scopes, clock, Interval, NullLogger.Instance)
    {
        protected override Task RunOnceAsync(IServiceProvider services, CancellationToken cancellationToken)
        {
            run(services.GetRequiredService<ScopeMarker>().Id);
            return Task.CompletedTask;
        }
    }

    private sealed class ScopeMarker
    {
        private static int _last;

        public int Id { get; } = Interlocked.Increment(ref _last);
    }

    /// <summary>Tells when the job has begun to wait: moving the clock earlier would miss the wait.</summary>
    private sealed class SignallingClock : FakeTimeProvider
    {
        private readonly TaskCompletionSource _created = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task TimerCreated => _created.Task;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            _created.TrySetResult();
            return timer;
        }
    }
}
