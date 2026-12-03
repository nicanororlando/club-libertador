using System.Diagnostics.Metrics;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Observability;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Modules.Members.Public;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Members.Features.Members;

/// <summary>
/// Finds the caller's member (only <see cref="MembersRepository.AccessFields"/>), or creates it with <see cref="MemberCreated"/> in one
/// transaction on the first request (a parallel first request loses on the unique <c>authSubject</c> and re-reads the winner), refreshes
/// the profile from the token, keeps the member for the request (<see cref="RequestMember"/>), and evaluates the entitlement rule.
/// </summary>
internal sealed partial class MemberResolver(
    IMembersRepository members,
    RequestMember requestMember,
    IMongoUnitOfWork unitOfWork,
    IOutbox outbox,
    TimeProvider timeProvider,
    ClubApiMeter meter,
    ILogger<MemberResolver> logger) : ICallerResolver
{
    private const int DuplicateKey = 11000;
    private const string TransientTransactionError = "TransientTransactionError";

    private readonly Counter<long> _created = meter.Meter.CreateCounter<long>(
        "club_api.members.created", description: "Members created on their first request");

    public async Task<CallerAccess?> ResolveAsync(CallerIdentity identity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var claims = new ProfileClaims(identity.Email, identity.EmailVerified, Truncate(identity.Name));

        var member = await members.FindForAccessAsync(identity.Subject, cancellationToken);
        if (member is null)
        {
            if (await members.IsDeletedSubjectAsync(identity.Subject, cancellationToken))
            {
                return null;
            }

            member = await CreateAsync(identity.Subject, claims, cancellationToken);
        }

        if (member.DeletionRequestedAt is not null)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        await members.RefreshProfileAsync(member, claims, now.UtcDateTime, cancellationToken);
        requestMember.Member = member;

        var entitlement = EntitlementRule.Evaluate(member, now);
        return new CallerAccess(
            member.PublicId,
            entitlement.EffectivePlan is { } plan ? UpperSnakeNames.Of(plan) : null,
            entitlement.Entitled,
            member.IsAdmin,
            member.EmailVerified,
            identity.MfaSatisfied);
    }

    private async Task<MemberDocument> CreateAsync(string subject, ProfileClaims claims, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var email = claims.Email ?? string.Empty;
        var displayName = claims.DisplayName ?? Truncate(LocalPart(email)) ?? string.Empty;
        var member = new MemberDocument
        {
            PublicId = Guid.CreateVersion7(now).ToString(),
            AuthSubject = subject,
            Email = email,
            EmailLower = SearchKey.Normalize(email),
            EmailExact = MemberDocument.ExactKey(email),
            EmailVerified = claims.EmailVerified ?? false,
            DisplayName = displayName,
            NameKey = SearchKey.Normalize(displayName),
            CreatedAt = now.UtcDateTime,
            UpdatedAt = now.UtcDateTime,
        };

        try
        {
            await unitOfWork.RunAsync(
                async session =>
                {
                    await members.InsertAsync(member, session, cancellationToken);
                    await outbox.AddAsync(new MemberCreated(member.PublicId), session, cancellationToken);
                },
                cancellationToken);
        }
        catch (Exception exception) when (IsLostRace(exception))
        {
            return await members.FindForAccessAsync(subject, cancellationToken)
                ?? throw new InvalidOperationException("The member insert conflicted but no member exists.", exception);
        }

        _created.Add(1);
        LogCreated(logger, member.PublicId);
        return member;
    }

    private static bool IsLostRace(Exception exception) =>
        exception is DependencyUnavailableException { Code: MongoUnitOfWork.BusyCode }
        || (exception is MongoException mongo && mongo.HasErrorLabel(TransientTransactionError))
        || exception is MongoWriteException { WriteError.Category: ServerErrorCategory.DuplicateKey }
        || exception is MongoCommandException { Code: DuplicateKey };

    private static string? LocalPart(string email)
    {
        var at = email.IndexOf('@', StringComparison.Ordinal);
        return at > 0 ? email[..at] : null;
    }

    private static string? Truncate(string? name) =>
        name is { Length: > MemberDocument.DisplayNameMaxLength } ? name[..MemberDocument.DisplayNameMaxLength] : name;

    [LoggerMessage(Level = LogLevel.Information, Message = "Member created; MemberId={MemberId}")]
    private static partial void LogCreated(ILogger logger, string memberId);
}
