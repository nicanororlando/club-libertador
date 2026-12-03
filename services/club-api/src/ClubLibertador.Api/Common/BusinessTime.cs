namespace ClubLibertador.Api.Common;

/// <summary>"Today" and calendar months in the club's time zone, from the injected <see cref="TimeProvider"/>.</summary>
public sealed class BusinessTime(TimeProvider timeProvider)
{
    public static TimeZoneInfo Zone { get; } = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    public DateTimeOffset Now => TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), Zone);

    public DateOnly Today => DateOnly.FromDateTime(Now.DateTime);

    /// <summary>The UTC range [start, end) of a business day.</summary>
    public static (DateTimeOffset StartUtc, DateTimeOffset EndUtc) DayRange(DateOnly day) =>
        (StartOfDayUtc(day), StartOfDayUtc(day.AddDays(1)));

    /// <summary>The UTC range [start, end) of a calendar month.</summary>
    public static (DateTimeOffset StartUtc, DateTimeOffset EndUtc) MonthRange(int year, int month)
    {
        var first = new DateOnly(year, month, 1);
        return (StartOfDayUtc(first), StartOfDayUtc(first.AddMonths(1)));
    }

    public (DateTimeOffset StartUtc, DateTimeOffset EndUtc) CurrentMonth()
    {
        var today = Today;
        return MonthRange(today.Year, today.Month);
    }

    /// <summary><paramref name="months"/> calendar months after <paramref name="instant"/> on the club's wall clock, in UTC.</summary>
    public static DateTimeOffset AddMonths(DateTimeOffset instant, int months)
    {
        var local = TimeZoneInfo.ConvertTime(instant, Zone).DateTime.AddMonths(months);
        return new DateTimeOffset(local, Zone.GetUtcOffset(local)).ToUniversalTime();
    }

    /// <summary>The next <paramref name="at"/> on the club's wall clock strictly after <paramref name="now"/>, in UTC (daily jobs).</summary>
    public static DateTimeOffset NextRun(DateTimeOffset now, TimeOnly at)
    {
        var local = TimeZoneInfo.ConvertTime(now, Zone);
        var candidate = DateOnly.FromDateTime(local.DateTime).ToDateTime(at, DateTimeKind.Unspecified);
        if (candidate <= local.DateTime)
        {
            candidate = candidate.AddDays(1);
        }

        return new DateTimeOffset(candidate, Zone.GetUtcOffset(candidate)).ToUniversalTime();
    }

    private static DateTimeOffset StartOfDayUtc(DateOnly day)
    {
        var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, Zone.GetUtcOffset(local)).ToUniversalTime();
    }
}
