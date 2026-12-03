using System.Collections.Concurrent;
using ClubLibertador.Api.Modules.Members.Features.Members;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Support;

/// <summary>The real members repository with call counts and per-member hooks, to observe reads and force races.</summary>
internal sealed class MembersRepositoryProbe(IMembersRepository inner) : IMembersRepository
{
    private readonly ConcurrentDictionary<string, int> _findByIdCalls = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, MemberDocument> _accessReads = new(StringComparer.Ordinal);

    /// <summary>Runs before <see cref="SetComplimentaryAsync"/> writes to the member with this id.</summary>
    public ConcurrentDictionary<string, Func<Task>> BeforeSetComplimentary { get; } = new(StringComparer.Ordinal);

    public int FindByIdCalls(string memberId) => _findByIdCalls.GetValueOrDefault(memberId);

    public MemberDocument? LastAccessRead(string authSubject) => _accessReads.GetValueOrDefault(authSubject);

    public async Task<MemberDocument?> FindForAccessAsync(string authSubject, CancellationToken cancellationToken)
    {
        var member = await inner.FindForAccessAsync(authSubject, cancellationToken);
        if (member is not null)
        {
            _accessReads[authSubject] = member;
        }

        return member;
    }

    public Task<MemberDocument?> FindByIdAsync(string memberId, CancellationToken cancellationToken)
    {
        _findByIdCalls.AddOrUpdate(memberId, 1, (_, count) => count + 1);
        return inner.FindByIdAsync(memberId, cancellationToken);
    }

    public Task<IReadOnlyList<MemberDocument>> FindManyAsync(IReadOnlyCollection<string> memberIds, CancellationToken cancellationToken) =>
        inner.FindManyAsync(memberIds, cancellationToken);

    public Task<bool> IsDeletedSubjectAsync(string authSubject, CancellationToken cancellationToken) =>
        inner.IsDeletedSubjectAsync(authSubject, cancellationToken);

    public Task InsertAsync(MemberDocument member, IClientSessionHandle session, CancellationToken cancellationToken) =>
        inner.InsertAsync(member, session, cancellationToken);

    public Task<bool> RefreshProfileAsync(MemberDocument member, ProfileClaims claims, DateTime now, CancellationToken cancellationToken) =>
        inner.RefreshProfileAsync(member, claims, now, cancellationToken);

    public Task<bool> SetAdminAsync(
        string memberId, bool isAdmin, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken) =>
        inner.SetAdminAsync(memberId, isAdmin, now, session, cancellationToken);

    public Task<bool> AnyAdminAsync(CancellationToken cancellationToken) => inner.AnyAdminAsync(cancellationToken);

    public Task<IReadOnlyList<string>> FindVerifiedIdsByEmailAsync(string email, int limit, CancellationToken cancellationToken) =>
        inner.FindVerifiedIdsByEmailAsync(email, limit, cancellationToken);

    public async Task<bool> SetComplimentaryAsync(
        string memberId,
        long expectedVersion,
        ComplimentaryAccess complimentary,
        DateTime now,
        IClientSessionHandle session,
        CancellationToken cancellationToken)
    {
        if (BeforeSetComplimentary.TryGetValue(memberId, out var hook))
        {
            await hook();
        }

        return await inner.SetComplimentaryAsync(memberId, expectedVersion, complimentary, now, session, cancellationToken);
    }

    public Task<bool> EndComplimentaryAsync(string memberId, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken) =>
        inner.EndComplimentaryAsync(memberId, now, session, cancellationToken);

    public Task<MemberDocument?> FindByIdAsync(string memberId, IClientSessionHandle session, CancellationToken cancellationToken) =>
        inner.FindByIdAsync(memberId, session, cancellationToken);

    public Task SetBusinessPlanUntilAsync(
        string memberId, DateTime? until, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken) =>
        inner.SetBusinessPlanUntilAsync(memberId, until, now, session, cancellationToken);

    public Task<bool> ApplySubscriptionEventAsync(
        string memberId,
        DateTime occurredAt,
        long sequence,
        UpdateDefinition<MemberDocument> changes,
        DateTime now,
        IClientSessionHandle session,
        CancellationToken cancellationToken) =>
        inner.ApplySubscriptionEventAsync(memberId, occurredAt, sequence, changes, now, session, cancellationToken);

    public Task SetSubscriptionAsync(
        string memberId, SubscriptionState subscription, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken) =>
        inner.SetSubscriptionAsync(memberId, subscription, now, session, cancellationToken);

    public Task<bool> MarkDeletionRequestedAsync(
        string memberId, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken) =>
        inner.MarkDeletionRequestedAsync(memberId, now, session, cancellationToken);

    public Task DeleteWithTombstoneAsync(
        string memberId, string authSubject, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken) =>
        inner.DeleteWithTombstoneAsync(memberId, authSubject, now, session, cancellationToken);
}

/// <summary>The app with <see cref="MembersRepositoryProbe"/> in place of the members repository.</summary>
public sealed class ProbedMembersFactory : ApiFactory
{
    public ProbedMembersFactory() => WithServices(services => services.AddSingleton<IMembersRepository>(
        provider => new MembersRepositoryProbe(new MembersRepository(provider.GetRequiredService<IMongoDatabase>()))));

    internal MembersRepositoryProbe Probe => (MembersRepositoryProbe)Services.GetRequiredService<IMembersRepository>();
}
