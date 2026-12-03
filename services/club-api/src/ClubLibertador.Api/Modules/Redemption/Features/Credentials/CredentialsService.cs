using System.Diagnostics.Metrics;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.Observability;
using ClubLibertador.Api.Modules.Members.Public;
using Microsoft.Extensions.Options;

namespace ClubLibertador.Api.Modules.Redemption.Features.Credentials;

/// <summary>
/// A live credential (spec 17): the QR's link (<c>{APP_PUBLIC_URL}/r/{token}</c>), the two words (noun, adjective), when it stops working,
/// when the app must ask for the next one, and the member's name and plan for the screen.
/// </summary>
public sealed record CredentialResponse(
    Uri QrUrl,
    IReadOnlyList<string> Words,
    DateTimeOffset ExpiresAt,
    int RefreshAfterSeconds,
    string MemberDisplayName,
    PlanCode? Plan);

internal static class CredentialErrorCodes
{
    public const string Unavailable = "credential_unavailable";
}

/// <summary><c>club_api.credentials.issued</c> and <c>club_api.credentials.word_retries</c>.</summary>
internal sealed class CredentialMetrics(ClubApiMeter meter)
{
    private readonly Counter<long> _issued = meter.Meter.CreateCounter<long>(
        "club_api.credentials.issued", description: "Live credentials issued");

    private readonly Counter<long> _wordRetries = meter.Meter.CreateCounter<long>(
        "club_api.credentials.word_retries", description: "Two-word pairs rejected because an unexpired credential had them");

    public void Issued() => _issued.Add(1);

    public void WordRetry() => _wordRetries.Add(1);
}

/// <summary>
/// Issues live credentials (spec 17): each is valid <see cref="Lifetime"/> and the app renews it every <see cref="RefreshAfter"/>, so a QR on
/// screen is never older than 45 s; earlier unexpired ones stay valid until they expire. The words are unique among unexpired credentials:
/// a pair in use is rejected and another drawn, up to <see cref="MaxWordRetries"/> times, and the unique index on words and window catches
/// the remaining race.
/// </summary>
internal sealed partial class CredentialsService(
    ICredentialsRepository credentials,
    CredentialWords words,
    CredentialTokenCodec codec,
    IMemberDirectory members,
    IOptions<AppOptions> app,
    CredentialMetrics metrics,
    TimeProvider timeProvider,
    ILogger<CredentialsService> logger)
{
    public const int MaxWordRetries = 5;
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(45);
    public static readonly TimeSpan RefreshAfter = TimeSpan.FromSeconds(25);
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(30);

    public async Task<CredentialResponse> IssueAsync(string memberId, CancellationToken cancellationToken)
    {
        var member = await members.GetAsync(memberId, cancellationToken)
            ?? throw new InvalidOperationException("The caller's member was resolved for this request but no longer exists.");
        var now = timeProvider.GetUtcNow();
        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds());
        var expiresAt = issuedAt + Lifetime;
        for (var attempt = 0; attempt <= MaxWordRetries; attempt++)
        {
            var pair = words.Pick();
            var credential = new CredentialDocument
            {
                PublicId = CredentialTokenCodec.NewCredentialId(),
                MemberId = memberId,
                WordsKey = pair.Key,
                Window = issuedAt.ToUnixTimeSeconds() / (long)Window.TotalSeconds,
                IssuedAt = issuedAt.UtcDateTime,
                ExpiresAt = expiresAt.UtcDateTime,
            };
            if (!await credentials.ExistsUnexpiredAsync(pair.Key, issuedAt.UtcDateTime, cancellationToken)
                && await credentials.TryInsertAsync(credential, cancellationToken))
            {
                metrics.Issued();
                return new CredentialResponse(
                    QrUrl(codec.Encode(credential.PublicId, expiresAt)),
                    [pair.Noun, pair.Adjective],
                    expiresAt,
                    (int)RefreshAfter.TotalSeconds,
                    member.DisplayName,
                    member.EffectivePlan);
            }

            metrics.WordRetry();
        }

        LogWordsExhausted(logger, MaxWordRetries + 1);
        throw new DependencyUnavailableException(CredentialErrorCodes.Unavailable, "The credential couldn't be issued. Try again.");
    }

    private Uri QrUrl(string token) => new($"{app.Value.PublicUrl!.TrimEnd('/')}/r/{token}", UriKind.Absolute);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No free two-word pair for a credential; Attempts={Attempts}")]
    private static partial void LogWordsExhausted(ILogger logger, int attempts);
}
