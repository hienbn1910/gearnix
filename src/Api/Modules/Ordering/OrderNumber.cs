using System.Globalization;

namespace Gearnix.Api.Modules.Ordering;

/// <summary>
/// Human-readable order numbers, e.g. <c>GN-20261213-000123</c> (Workflow.md §6.6): the date in Vietnam time, then the
/// value of the order-number sequence, at least six digits.
/// </summary>
public static class OrderNumber
{
    /// <summary>
    /// Vietnam time is UTC+7 all year (no daylight saving time since 1975). A fixed offset gives the same dates as the
    /// <c>Asia/Ho_Chi_Minh</c> time zone without needing time-zone data in the container.
    /// </summary>
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public static string Format(long sequenceValue, DateTimeOffset now)
    {
        var vietnamDate = now.ToOffset(VietnamOffset);
        return string.Create(CultureInfo.InvariantCulture, $"GN-{vietnamDate:yyyyMMdd}-{sequenceValue:D6}");
    }
}
