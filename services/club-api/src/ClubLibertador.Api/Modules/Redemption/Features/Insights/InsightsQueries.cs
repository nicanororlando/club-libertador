using System.Globalization;
using System.Text;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Modules.Catalog.Public;
using ClubLibertador.Api.Modules.Redemption.Features.Redemptions;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace ClubLibertador.Api.Modules.Redemption.Features.Insights;

/// <summary>The owner's promotion with its views (spec 19); <c>status</c> is <c>ACTIVE</c> or <c>ENDED</c>.</summary>
public sealed record AnalyticsPromotion(string Id, string Title, long ViewCount, string Status);

/// <summary>Redemption counts over business days (Buenos Aires): today, the last 7 and 30 days (today included), and the current promotion's total.</summary>
public sealed record AnalyticsRedemptions(long Today, long Last7Days, long Last30Days, long CurrentPromotionTotal);

public sealed record DailyCount(DateOnly Date, long Count);

/// <summary>Counts only (owners never see who redeemed): the current promotion, redemption totals and the last 30 business days, zero-filled.</summary>
public sealed record BusinessAnalytics(AnalyticsPromotion? Promotion, AnalyticsRedemptions Redemptions, IReadOnlyList<DailyCount> Daily);

/// <summary>A redemption as admins see it (spec 19, the admin privacy exception of spec 11).</summary>
public sealed record AdminRedemptionResponse(
    string Id,
    DateTimeOffset RedeemedAt,
    string BusinessId,
    string BusinessName,
    string PromotionTitle,
    string MemberId,
    string MemberDisplayName,
    RedemptionMethod Method);

public sealed record RedemptionStatsResponse(long Today, long Last7Days, long Last30Days);

/// <summary>Filters of the admin report: business days <c>from</c>..<c>to</c> (<c>YYYY-MM-DD</c>, inclusive, Buenos Aires) and a business.</summary>
public sealed record AdminRedemptionSearch(
    [FromQuery(Name = "from")] string? From, [FromQuery(Name = "to")] string? To, [FromQuery(Name = "businessId")] string? BusinessId)
{
    public static DateOnly? ParseDay(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    /// <summary>The UTC range of the business days [from 00:00, the day after to 00:00).</summary>
    internal RedemptionFilter ToFilter() => new(
        ParseDay(From) is { } from ? BusinessTime.DayRange(from).StartUtc.UtcDateTime : null,
        ParseDay(To) is { } to ? BusinessTime.DayRange(to).EndUtc.UtcDateTime : null,
        BusinessId);
}

internal sealed class AdminRedemptionSearchValidator : AbstractValidator<AdminRedemptionSearch>
{
    public const int MaxDays = 366;
    public const int IdMaxLength = 64;

    public AdminRedemptionSearchValidator()
    {
        RuleFor(s => s.From).Must(BeADay).When(s => s.From is not null).WithMessage("from must be a date (YYYY-MM-DD).");
        RuleFor(s => s.To).Must(BeADay).When(s => s.To is not null).WithMessage("to must be a date (YYYY-MM-DD).");
        RuleFor(s => s.BusinessId).MaximumLength(IdMaxLength);
        RuleFor(s => s.To)
            .Must((search, _) => AdminRedemptionSearch.ParseDay(search.From) <= AdminRedemptionSearch.ParseDay(search.To))
            .When(s => AdminRedemptionSearch.ParseDay(s.From) is not null && AdminRedemptionSearch.ParseDay(s.To) is not null)
            .WithMessage("from must not be after to.");
        RuleFor(s => s.To)
            .Must((search, _) => AdminRedemptionSearch.ParseDay(search.To)!.Value.DayNumber - AdminRedemptionSearch.ParseDay(search.From)!.Value.DayNumber < MaxDays)
            .When(s => AdminRedemptionSearch.ParseDay(s.From) <= AdminRedemptionSearch.ParseDay(s.To))
            .WithMessage($"The range must span at most {MaxDays} days.");
    }

    private static bool BeADay(string? value) => AdminRedemptionSearch.ParseDay(value) is not null;
}

/// <summary>
/// Redemption insights (spec 19) over the spec 18 indexes: the owner's analytics (business day boundaries from <see cref="BusinessTime"/>,
/// daily counts grouped in Buenos Aires time by MongoDB), the admin report and its CSV, and the platform counts for the dashboard.
/// </summary>
internal sealed class InsightsQueries(IRedemptionsRepository redemptions, IBusinessDirectory directory, BusinessTime businessTime)
{
    public const int DailyDays = 30;
    public const int MaxExportRows = 10_000;

    public async Task<BusinessAnalytics> BusinessAnalyticsAsync(string memberId, CancellationToken cancellationToken)
    {
        var business = await directory.GetByOwnerAsync(memberId, cancellationToken)
            ?? throw new NotFoundException("business_not_found", "The member has no business.");
        var today = businessTime.Today;
        var first = today.AddDays(1 - DailyDays);
        var counts = (await redemptions.CountDailyAsync(business.BusinessId, BusinessTime.DayRange(first).StartUtc.UtcDateTime, cancellationToken))
            .ToDictionary(d => d.Date, d => d.Count, StringComparer.Ordinal);
        var daily = Enumerable.Range(0, DailyDays)
            .Select(offset => first.AddDays(offset))
            .Select(day => new DailyCount(day, counts.GetValueOrDefault(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))))
            .ToList();
        var promotion = await directory.GetCurrentPromotionAsync(business.BusinessId, cancellationToken);
        var promotionTotal = promotion is null ? 0 : await redemptions.CountByPromotionAsync(promotion.PromotionId, cancellationToken);
        return new BusinessAnalytics(
            promotion is null ? null : new AnalyticsPromotion(promotion.PromotionId, promotion.Title, promotion.ViewCount, promotion.Status),
            new AnalyticsRedemptions(daily[^1].Count, daily.TakeLast(7).Sum(d => d.Count), daily.Sum(d => d.Count), promotionTotal),
            daily);
    }

    public async Task<(IReadOnlyList<AdminRedemptionResponse> Items, long Total)> ListAsync(
        AdminRedemptionSearch search, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        ArgumentNullException.ThrowIfNull(page);
        var filter = search.ToFilter();
        var items = await redemptions.ListAsync(filter, page.Offset, page.Limit, cancellationToken);
        var total = await redemptions.CountAsync(filter, cancellationToken);
        return ([.. items.Select(ToResponse)], total);
    }

    /// <summary>The CSV of the filtered redemptions (newest first); more than <see cref="MaxExportRows"/> → 400 <c>export_too_large</c>.</summary>
    public async Task<byte[]> ExportAsync(AdminRedemptionSearch search, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(search);
        var filter = search.ToFilter();
        if (await redemptions.CountAsync(filter, cancellationToken) > MaxExportRows)
        {
            throw new BadRequestException("export_too_large", $"The export is limited to {MaxExportRows} rows; narrow the dates or pick a business.");
        }

        return RedemptionsCsv.Write(await redemptions.ListAsync(filter, 0, MaxExportRows, cancellationToken));
    }

    public async Task<RedemptionStatsResponse> StatsAsync(CancellationToken cancellationToken)
    {
        var today = businessTime.Today;
        var end = BusinessTime.DayRange(today).EndUtc.UtcDateTime;
        return new RedemptionStatsResponse(
            await CountSinceAsync(today, end, cancellationToken),
            await CountSinceAsync(today.AddDays(-6), end, cancellationToken),
            await CountSinceAsync(today.AddDays(1 - DailyDays), end, cancellationToken));
    }

    /// <summary><c>canjes-{from}-{to}.csv</c>; an open start reads <c>inicio</c> and an open end is today.</summary>
    public string ExportFileName(AdminRedemptionSearch search)
    {
        ArgumentNullException.ThrowIfNull(search);
        var from = AdminRedemptionSearch.ParseDay(search.From)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "inicio";
        var to = (AdminRedemptionSearch.ParseDay(search.To) ?? businessTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return $"canjes-{from}-{to}.csv";
    }

    private Task<long> CountSinceAsync(DateOnly first, DateTime end, CancellationToken cancellationToken) =>
        redemptions.CountAsync(new RedemptionFilter(BusinessTime.DayRange(first).StartUtc.UtcDateTime, end, null), cancellationToken);

    private static AdminRedemptionResponse ToResponse(RedemptionDocument redemption) => new(
        redemption.PublicId,
        new DateTimeOffset(DateTime.SpecifyKind(redemption.RedeemedAt, DateTimeKind.Utc)),
        redemption.BusinessId,
        redemption.BusinessName,
        redemption.PromotionTitle,
        redemption.MemberId,
        redemption.MemberDisplayName,
        redemption.Method);
}

/// <summary>
/// The admin report as CSV for Spanish Excel (spec 19): UTF-8 with BOM, <c>;</c> separator, CRLF, dates in Buenos Aires
/// (<c>dd/MM/yyyy HH:mm</c>); cells starting with <c>=</c>, <c>+</c>, <c>-</c>, <c>@</c>, tab or CR get a leading <c>'</c> (CSV injection).
/// </summary>
internal static class RedemptionsCsv
{
    public const string Header = "Fecha;Comercio;Promoción;Socio;Método";

    public static byte[] Write(IEnumerable<RedemptionDocument> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var csv = new StringBuilder().Append(Header).Append("\r\n");
        foreach (var row in rows)
        {
            var local = TimeZoneInfo.ConvertTime(new DateTimeOffset(DateTime.SpecifyKind(row.RedeemedAt, DateTimeKind.Utc)), BusinessTime.Zone);
            csv.Append(Cell(local.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture))).Append(';')
                .Append(Cell(row.BusinessName)).Append(';')
                .Append(Cell(row.PromotionTitle)).Append(';')
                .Append(Cell(row.MemberDisplayName)).Append(';')
                .Append(row.Method == RedemptionMethod.Words ? "Palabras" : "QR")
                .Append("\r\n");
        }

        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv.ToString())];
    }

    internal static string Cell(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            value = "'" + value;
        }

        return value.AsSpan().IndexOfAny(";\"\r\n") >= 0 ? $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : value;
    }
}
