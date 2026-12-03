using ClubLibertador.Api.Common;
using Microsoft.Extensions.Time.Testing;

namespace ClubLibertador.UnitTests.Common;

public sealed class BusinessTimeTests
{
    [Fact]
    public void Today_BeforeMidnightInBuenosAires_IsThePreviousUtcDay()
    {
        var time = new BusinessTime(new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 2, 30, 0, TimeSpan.Zero)));

        Assert.Equal(new DateOnly(2025, 12, 31), time.Today);
        Assert.Equal(TimeSpan.FromHours(-3), time.Now.Offset);
    }

    [Fact]
    public void DayRange_IsLocalMidnightToMidnightInUtc()
    {
        var (start, end) = BusinessTime.DayRange(new DateOnly(2026, 3, 10));

        Assert.Equal(new DateTimeOffset(2026, 3, 10, 3, 0, 0, TimeSpan.Zero), start);
        Assert.Equal(new DateTimeOffset(2026, 3, 11, 3, 0, 0, TimeSpan.Zero), end);
    }

    [Fact]
    public void CurrentMonth_UsesTheLocalCalendarMonth()
    {
        var time = new BusinessTime(new FakeTimeProvider(new DateTimeOffset(2026, 3, 1, 1, 0, 0, TimeSpan.Zero)));

        var (start, end) = time.CurrentMonth();

        Assert.Equal(new DateTimeOffset(2026, 2, 1, 3, 0, 0, TimeSpan.Zero), start);
        Assert.Equal(new DateTimeOffset(2026, 3, 1, 3, 0, 0, TimeSpan.Zero), end);
    }

    [Theory]
    [InlineData("2026-01-31T15:00:00Z", 1, "2026-02-28T15:00:00Z")]
    [InlineData("2026-03-01T01:00:00Z", 1, "2026-03-29T01:00:00Z")]
    [InlineData("2026-11-15T12:00:00Z", 3, "2027-02-15T12:00:00Z")]
    public void AddMonths_CountsCalendarMonthsOnTheClubsWallClock(string instant, int months, string expected) =>
        Assert.Equal(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            BusinessTime.AddMonths(DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture), months));
}
