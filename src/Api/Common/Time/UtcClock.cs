namespace Gearnix.Api.Common.Time;

/// <summary>"Now" for timestamps saved to the database, shared by the modules.</summary>
public static class UtcClock
{
    /// <summary>
    /// The current UTC time, cut to whole microseconds: PostgreSQL stores no finer, so the value returned right after
    /// saving equals the value read back later.
    /// </summary>
    public static DateTimeOffset UtcNow(TimeProvider timeProvider)
    {
        var now = timeProvider.GetUtcNow();
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMicrosecond));
    }
}
