using System.Buffers.Text;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using System.Text;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Observability;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.Api.Modules.Catalog.Public;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.Api.Modules.Redemption.Features.Credentials;
using ClubLibertador.Api.Modules.Redemption.Features.Devices;
using ClubLibertador.Api.Modules.Redemption.Public;
using FluentValidation;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Redemption.Features.Redemptions;

/// <summary>Exactly one of the scanned QR's <c>token</c> or the two typed <c>words</c> (noun, adjective).</summary>
public sealed record RedemptionRequest(string? Token, IReadOnlyList<string>? Words);

/// <summary>The green screen: the member's display name (no other personal data), the promotion and when.</summary>
public sealed record RedemptionResult(string Id, string MemberDisplayName, string PromotionTitle, DateTimeOffset RedeemedAt, RedemptionMethod Method);

internal static class RedemptionErrorCodes
{
    public const string CredentialInvalid = "credential_invalid";
    public const string CredentialExpired = "credential_expired";
    public const string CredentialUsed = "credential_used";
    public const string AmbiguousCode = "ambiguous_code";
    public const string MembershipInactive = "membership_inactive";
    public const string NoActivePromotion = "no_active_promotion";
    public const string DeviceLocked = "device_locked";
    public const string LimitReached = "redemption_limit_reached";
}

internal sealed class RedemptionRequestValidator : AbstractValidator<RedemptionRequest>
{
    public const int MaxWordLength = 40;

    public RedemptionRequestValidator()
    {
        RuleFor(r => r)
            .Must(r => (r.Token is null) != (r.Words is null))
            .OverridePropertyName("token")
            .WithMessage("Send either the QR token or the two words.");
        RuleFor(r => r.Token).NotEmpty().MaximumLength(CredentialTokenCodec.MaxLength).When(r => r.Token is not null);
        RuleFor(r => r.Words)
            .Must(words => words!.Count == 2 && words.All(w => w?.Trim().Length is > 0 and <= MaxWordLength))
            .When(r => r.Words is not null)
            .WithMessage($"Send the two words (noun and adjective), each up to {MaxWordLength} characters.");
    }
}

/// <summary>
/// <c>club_api.redemptions{method,result}</c> (result = <c>ok</c> or the error code), <c>club_api.redemptions.duration</c> (ms, verify
/// p95 alert) and <c>club_api.devices.word_lockouts</c>.
/// </summary>
internal sealed class RedemptionMetrics(ClubApiMeter meter)
{
    private readonly Counter<long> _redemptions = meter.Meter.CreateCounter<long>(
        "club_api.redemptions", description: "Redemption attempts by method and result");

    private readonly Histogram<double> _duration = meter.Meter.CreateHistogram<double>(
        "club_api.redemptions.duration", unit: "ms", description: "Time to verify and record a redemption");

    private readonly Counter<long> _lockouts = meter.Meter.CreateCounter<long>(
        "club_api.devices.word_lockouts", description: "Two-word attempts refused because the device or business is locked");

    public void Recorded(RedemptionMethod method, string result, TimeSpan elapsed)
    {
        var methodTag = new KeyValuePair<string, object?>("method", UpperSnakeNames.Of(method));
        _redemptions.Add(1, methodTag, new KeyValuePair<string, object?>("result", result));
        _duration.Record(elapsed.TotalMilliseconds, methodTag);
    }

    public void Lockout() => _lockouts.Add(1);
}

/// <summary>A two-word attempt's permits in the device's and the business's windows, or how long the words stay locked (no permit held).</summary>
internal sealed record WordAttempt(TimeSpan? LockedFor, IReadOnlyList<RateLimitReservation> Permits);

/// <summary>
/// Two-word guessing limits (spec 18, <c>security.md</c>): every attempt takes a permit in the shared limiter per device
/// (<c>word-failures-device</c>, 5) and per business (<c>word-failures-business</c>, 20) in 10-minute windows before the words are looked up,
/// so parallel attempts can't outrun the limits. Wrong words keep their permits (the failure counts); any other outcome gives them back. A
/// full window locks the words until it ends (QR scans still work).
/// </summary>
internal sealed class WordAttemptLimits(IRateLimiter limiter)
{
    /// <summary>Reserves the attempt; <see cref="WordAttempt.LockedFor"/> says how long the device or its business stays locked instead.</summary>
    public async Task<WordAttempt> ReserveAsync(CounterDevice device, CancellationToken cancellationToken)
    {
        var perDevice = await limiter.TryReserveAsync(RateLimitPolicies.WordFailuresPerDevice, DeviceKey(device), cancellationToken);
        if (!perDevice.IsAllowed)
        {
            return new WordAttempt(perDevice.RetryAfter, []);
        }

        var perBusiness = await limiter.TryReserveAsync(RateLimitPolicies.WordFailuresPerBusiness, BusinessKey(device), cancellationToken);
        if (!perBusiness.IsAllowed)
        {
            await limiter.ReleaseAsync(perDevice, CancellationToken.None);
            return new WordAttempt(perBusiness.RetryAfter, []);
        }

        return new WordAttempt(null, [perDevice, perBusiness]);
    }

    /// <summary>The attempt wasn't a wrong guess: it stops counting towards the lockouts.</summary>
    public async Task ReleaseAsync(WordAttempt attempt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        foreach (var permit in attempt.Permits)
        {
            await limiter.ReleaseAsync(permit, cancellationToken);
        }
    }

    private static string DeviceKey(CounterDevice device) => $"device:{device.DeviceId}";

    private static string BusinessKey(CounterDevice device) => $"business:{device.BusinessId}";
}

/// <summary>
/// Redemption-limit claims (spec 21): the claim id is base64url SHA-256 of <c>"{promotionId}:{memberId}"</c> (once per promotion) or
/// <c>"{promotionId}:{memberId}:{yyyy-MM-dd}"</c> (once per business day), so it reveals no member id; it expires a day after the limit
/// stops applying.
/// </summary>
internal static class RedemptionClaims
{
    public static RedemptionClaimDocument? For(VisiblePromotion promotion, string memberId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(promotion);
        switch (promotion.RedemptionLimit)
        {
            case RedemptionLimit.OncePerDay:
                var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, BusinessTime.Zone).DateTime);
                var (_, endOfDay) = BusinessTime.DayRange(today);
                return New(promotion, $"{promotion.PromotionId}:{memberId}:{today:yyyy-MM-dd}", endOfDay.AddDays(1));
            case RedemptionLimit.OncePerPromotion:
                return New(promotion, $"{promotion.PromotionId}:{memberId}", promotion.ExpiresAt.AddDays(1));
            default:
                return null;
        }
    }

    private static RedemptionClaimDocument New(VisiblePromotion promotion, string key, DateTimeOffset expiresAt) => new()
    {
        Id = Base64Url.EncodeToString(SHA256.HashData(Encoding.UTF8.GetBytes(key))),
        PromotionId = promotion.PromotionId,
        ExpiresAt = expiresAt.UtcDateTime,
    };
}

/// <summary>
/// The redemption flow (spec 18): (1) verify the token, or find the credential by its words (the attempt reserved under the word lockouts
/// first); (2) consume it with one atomic update outside any transaction, so it stays used whatever fails next; (3) the member must be
/// entitled now; (4) the device's business must have a visible promotion; (5) one transaction inserts the limit claim (spec 21), the
/// redemption with snapshots and <see cref="RedemptionRecorded"/>. The business always comes from the device, never from the request.
/// </summary>
internal sealed partial class RedemptionsService(
    ICredentialVerifier verifier,
    WordAttemptLimits wordLimits,
    IMemberDirectory members,
    IBusinessDirectory directory,
    IRedemptionsRepository redemptions,
    IOutbox outbox,
    IMongoUnitOfWork unitOfWork,
    RedemptionMetrics metrics,
    TimeProvider timeProvider,
    ILogger<RedemptionsService> logger)
{

    public async Task<RedemptionResult> RedeemAsync(CounterDevice device, RedemptionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(request);
        var started = Stopwatch.GetTimestamp();
        var method = request.Token is null ? RedemptionMethod.Words : RedemptionMethod.Qr;
        try
        {
            var result = await RedeemCoreAsync(device, request, method, cancellationToken);
            metrics.Recorded(method, "ok", Stopwatch.GetElapsedTime(started));
            return result;
        }
        catch (ApiException exception)
        {
            metrics.Recorded(method, exception.Code, Stopwatch.GetElapsedTime(started));
            throw;
        }
    }

    private async Task<RedemptionResult> RedeemCoreAsync(
        CounterDevice device, RedemptionRequest request, RedemptionMethod method, CancellationToken cancellationToken)
    {
        var credential = await ConsumeAsync(device, request, method, cancellationToken);
        var member = await members.GetAsync(credential.MemberId, cancellationToken);
        if (member is not { Entitled: true })
        {
            throw new UnprocessableException(RedemptionErrorCodes.MembershipInactive, "The membership isn't active.");
        }

        var promotion = await directory.GetVisiblePromotionAsync(device.BusinessId, cancellationToken)
            ?? throw new UnprocessableException(RedemptionErrorCodes.NoActivePromotion, "The business has no active promotion.");

        var now = timeProvider.GetUtcNow();
        var redemption = new RedemptionDocument
        {
            PublicId = Guid.CreateVersion7(now).ToString(),
            BusinessId = device.BusinessId,
            BusinessName = device.BusinessName,
            PromotionId = promotion.PromotionId,
            PromotionTitle = promotion.Title,
            MemberId = member.Id,
            MemberDisplayName = member.DisplayName,
            DeviceId = device.DeviceId,
            Method = method,
            CredentialId = credential.CredentialId,
            RedeemedAt = StoredTime.Truncate(now.UtcDateTime),
        };
        await RecordAsync(redemption, RedemptionClaims.For(promotion, member.Id, now), promotion.RedemptionLimit, cancellationToken);
        LogRecorded(logger, redemption.PublicId, device.DeviceId, device.BusinessId);
        return new RedemptionResult(
            redemption.PublicId,
            redemption.MemberDisplayName,
            redemption.PromotionTitle,
            new DateTimeOffset(redemption.RedeemedAt, TimeSpan.Zero),
            method);
    }

    private async Task<ConsumedCredential> ConsumeAsync(
        CounterDevice device, RedemptionRequest request, RedemptionMethod method, CancellationToken cancellationToken)
    {
        var check = method == RedemptionMethod.Qr
            ? await verifier.ConsumeTokenAsync(request.Token!, device.DeviceId, cancellationToken)
            : await ConsumeWordsAsync(device, request.Words!, cancellationToken);
        return check.Credential ?? throw Failure(check.Failure);
    }

    /// <summary>
    /// Looks the words up under the lockouts. The attempt is reserved first, so it counts while it is verified, and stays counted only when
    /// the words are wrong (or the lookup itself failed); the permits are given back even if the caller went away meanwhile.
    /// </summary>
    private async Task<CredentialCheck> ConsumeWordsAsync(CounterDevice device, IReadOnlyList<string> words, CancellationToken cancellationToken)
    {
        var attempt = await wordLimits.ReserveAsync(device, cancellationToken);
        if (attempt.LockedFor is { } retryAfter)
        {
            metrics.Lockout();
            LogWordsLocked(logger, device.DeviceId, device.BusinessId);
            throw new TooManyRequestsException(
                RedemptionErrorCodes.DeviceLocked, retryAfter, "Too many wrong words; use the QR or try again later.");
        }

        var check = await verifier.ConsumeWordsAsync(words[0], words[1], device.DeviceId, cancellationToken);
        if (check.Failure != CredentialFailure.Invalid)
        {
            await wordLimits.ReleaseAsync(attempt, CancellationToken.None);
        }

        return check;
    }

    private async Task RecordAsync(
        RedemptionDocument redemption, RedemptionClaimDocument? claim, RedemptionLimit limit, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.RunAsync(
                async session =>
                {
                    if (claim is not null && !await redemptions.TryClaimAsync(claim, session, cancellationToken))
                    {
                        throw LimitReached(limit);
                    }

                    await redemptions.InsertAsync(redemption, session, cancellationToken);
                    await outbox.AddAsync(
                        new RedemptionRecorded(redemption.PublicId, redemption.BusinessId, redemption.PromotionId), session, cancellationToken);
                },
                cancellationToken);
        }
        catch (DependencyUnavailableException exception) when (claim is not null && exception.Code == MongoUnitOfWork.BusyCode)
        {
            // Only the claim can conflict (the credential was consumed once): a parallel redemption of the same member holds it.
            throw LimitReached(limit);
        }
    }

    private static ApiException Failure(CredentialFailure? failure) => failure switch
    {
        CredentialFailure.Expired => new UnprocessableException(RedemptionErrorCodes.CredentialExpired, "The credential expired."),
        CredentialFailure.Used => new UnprocessableException(RedemptionErrorCodes.CredentialUsed, "The credential was already used."),
        CredentialFailure.Ambiguous => new ConflictException(RedemptionErrorCodes.AmbiguousCode, "The words match more than one credential; scan the QR."),
        _ => new UnprocessableException(RedemptionErrorCodes.CredentialInvalid, "The credential isn't valid."),
    };

    private static UnprocessableException LimitReached(RedemptionLimit limit) =>
        new(RedemptionErrorCodes.LimitReached, "The member already used this promotion within its limit.")
        {
            Detail = new Dictionary<string, object>(StringComparer.Ordinal) { ["limit"] = UpperSnakeNames.Of(limit) },
        };

    [LoggerMessage(Level = LogLevel.Information, Message = "Redemption recorded; RedemptionId={RedemptionId} DeviceId={DeviceId} BusinessId={BusinessId}")]
    private static partial void LogRecorded(ILogger logger, string redemptionId, string deviceId, string businessId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Two-word attempt refused: too many failures; DeviceId={DeviceId} BusinessId={BusinessId}")]
    private static partial void LogWordsLocked(ILogger logger, string deviceId, string businessId);
}
