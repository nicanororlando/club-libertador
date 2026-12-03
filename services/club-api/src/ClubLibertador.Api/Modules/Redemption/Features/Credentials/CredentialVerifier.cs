namespace ClubLibertador.Api.Modules.Redemption.Features.Credentials;

/// <summary>Why a scanned token or typed words didn't consume a credential; spec 18 maps each to its 422/409 code.</summary>
internal enum CredentialFailure
{
    /// <summary>Bad signature or format, unknown token, or words matching no unexpired credential (<c>credential_invalid</c>).</summary>
    Invalid,

    /// <summary>Past its expiry (<c>credential_expired</c>).</summary>
    Expired,

    /// <summary>Already consumed (<c>credential_used</c>).</summary>
    Used,

    /// <summary>The words match two unexpired credentials (<c>ambiguous_code</c>: rescan the QR).</summary>
    Ambiguous,
}

/// <summary>A consumed credential: from now on it is used, whatever happens next in the redemption.</summary>
internal sealed record ConsumedCredential(string CredentialId, string MemberId, DateTimeOffset IssuedAt);

internal sealed record CredentialCheck(ConsumedCredential? Credential, CredentialFailure? Failure)
{
    public static CredentialCheck Failed(CredentialFailure failure) => new(null, failure);
}

/// <summary>
/// The verification primitives of the redemption flow (spec 18, steps 1–2): verify the QR token or find the credential by its words, then
/// consume it durably with one atomic update outside any transaction, recording the device. Later failures (membership, promotion) leave it
/// used; the member's screen renews it within 25 s.
/// </summary>
internal interface ICredentialVerifier
{
    Task<CredentialCheck> ConsumeTokenAsync(string token, string deviceId, CancellationToken cancellationToken);

    Task<CredentialCheck> ConsumeWordsAsync(string noun, string adjective, string deviceId, CancellationToken cancellationToken);
}

internal sealed class CredentialVerifier(ICredentialsRepository credentials, CredentialTokenCodec codec, TimeProvider timeProvider)
    : ICredentialVerifier
{
    public async Task<CredentialCheck> ConsumeTokenAsync(string token, string deviceId, CancellationToken cancellationToken)
    {
        var decoded = codec.Decode(token, timeProvider.GetUtcNow());
        return decoded.Status switch
        {
            CredentialTokenStatus.Invalid => CredentialCheck.Failed(CredentialFailure.Invalid),
            CredentialTokenStatus.Expired => CredentialCheck.Failed(CredentialFailure.Expired),
            _ => await ConsumeAsync(decoded.CredentialId!, deviceId, cancellationToken),
        };
    }

    public async Task<CredentialCheck> ConsumeWordsAsync(string noun, string adjective, string deviceId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var matches = await credentials.FindUnexpiredByWordsAsync(CredentialWords.KeyOf(noun, adjective), now, limit: 2, cancellationToken);
        return matches.Count switch
        {
            0 => CredentialCheck.Failed(CredentialFailure.Invalid),
            1 => await ConsumeAsync(matches[0].PublicId, deviceId, cancellationToken),
            _ => CredentialCheck.Failed(CredentialFailure.Ambiguous),
        };
    }

    private async Task<CredentialCheck> ConsumeAsync(string credentialId, string deviceId, CancellationToken cancellationToken)
    {
        var consumed = await credentials.TryConsumeAsync(credentialId, deviceId, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
        if (consumed is not null)
        {
            return new CredentialCheck(
                new ConsumedCredential(consumed.PublicId, consumed.MemberId, new DateTimeOffset(DateTime.SpecifyKind(consumed.IssuedAt, DateTimeKind.Utc))),
                null);
        }

        var current = await credentials.FindAsync(credentialId, cancellationToken);
        return CredentialCheck.Failed(current switch
        {
            null => CredentialFailure.Invalid,
            { UsedAt: not null } => CredentialFailure.Used,
            _ => CredentialFailure.Expired,
        });
    }
}
