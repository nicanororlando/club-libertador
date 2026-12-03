namespace ClubLibertador.Api.Common;

/// <summary>
/// BSON dates keep milliseconds; a value written and returned in the same response is truncated first, so the response shows what a
/// later read returns.
/// </summary>
public static class StoredTime
{
    public static DateTime Truncate(DateTime value) =>
        new(value.Ticks - (value.Ticks % TimeSpan.TicksPerMillisecond), DateTimeKind.Utc);

    public static DateTime UtcNow(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        return Truncate(timeProvider.GetUtcNow().UtcDateTime);
    }
}
