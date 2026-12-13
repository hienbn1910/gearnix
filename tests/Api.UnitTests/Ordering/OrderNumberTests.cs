using Gearnix.Api.Modules.Ordering;

namespace Gearnix.Api.UnitTests.Ordering;

/// <summary>Order numbers look like GN-20261213-000123, dated in Vietnam time (UTC+7, Workflow.md §6.6).</summary>
public sealed class OrderNumberTests
{
    [Fact]
    public void Format_DuringTheVietnamDay_UsesThatDateAndSixDigits()
    {
        var number = OrderNumber.Format(123, new DateTimeOffset(2026, 12, 13, 3, 0, 0, TimeSpan.Zero));

        Assert.Equal("GN-20261213-000123", number);
    }

    [Fact]
    public void Format_OneSecondBeforeMidnightInVietnam_UsesTheSameDate()
    {
        var number = OrderNumber.Format(1, new DateTimeOffset(2026, 12, 13, 16, 59, 59, TimeSpan.Zero));

        Assert.Equal("GN-20261213-000001", number);
    }

    [Fact]
    public void Format_AtMidnightInVietnam_UsesTheNextDate()
    {
        var number = OrderNumber.Format(1, new DateTimeOffset(2026, 12, 13, 17, 0, 0, TimeSpan.Zero));

        Assert.Equal("GN-20261214-000001", number);
    }

    [Fact]
    public void Format_TimeGivenWithAnotherOffset_StillUsesTheVietnamDate()
    {
        // 23:30 on 31 Dec in New York (UTC-5) is 11:30 on 1 Jan in Vietnam.
        var number = OrderNumber.Format(42, new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.FromHours(-5)));

        Assert.Equal("GN-20270101-000042", number);
    }

    [Fact]
    public void Format_SequenceAboveSixDigits_KeepsEveryDigit()
    {
        var number = OrderNumber.Format(1_234_567, new DateTimeOffset(2026, 12, 13, 3, 0, 0, TimeSpan.Zero));

        Assert.Equal("GN-20261213-1234567", number);
    }
}
