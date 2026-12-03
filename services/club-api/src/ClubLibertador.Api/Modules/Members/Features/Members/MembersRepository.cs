using ClubLibertador.Api.Common;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Members.Features.Members;

/// <summary>The caller's profile as the token states it; <c>null</c> fields weren't in the token and aren't changed.</summary>
internal sealed record ProfileClaims(string? Email, bool? EmailVerified, string? DisplayName);

internal interface IMembersRepository
{
    /// <summary>
    /// The caller's member with only the fields resolution and <c>GET /users/me</c> read (<see cref="MembersRepository.AccessFields"/>);
    /// read on every authenticated request, so keep it small.
    /// </summary>
    Task<MemberDocument?> FindForAccessAsync(string authSubject, CancellationToken cancellationToken);

    Task<MemberDocument?> FindByIdAsync(string memberId, CancellationToken cancellationToken);

    Task<IReadOnlyList<MemberDocument>> FindManyAsync(IReadOnlyCollection<string> memberIds, CancellationToken cancellationToken);

    Task<bool> IsDeletedSubjectAsync(string authSubject, CancellationToken cancellationToken);

    Task InsertAsync(MemberDocument member, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>
    /// Applies the token's profile when it differs from the stored one, to the database and to <paramref name="member"/>;
    /// returns whether anything changed.
    /// </summary>
    Task<bool> RefreshProfileAsync(MemberDocument member, ProfileClaims claims, DateTime now, CancellationToken cancellationToken);

    /// <summary>Sets the admin flag; <c>false</c> when the member doesn't exist.</summary>
    Task<bool> SetAdminAsync(string memberId, bool isAdmin, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken);

    Task<bool> AnyAdminAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Ids of verified, not deleted members whose email is exactly <paramref name="email"/> ignoring case
    /// (accents and other look-alike characters count), at most <paramref name="limit"/>.
    /// </summary>
    Task<IReadOnlyList<string>> FindVerifiedIdsByEmailAsync(string email, int limit, CancellationToken cancellationToken);

    /// <summary>Writes complimentary access if the member is still at <paramref name="expectedVersion"/>; <c>false</c> on a concurrent update.</summary>
    Task<bool> SetComplimentaryAsync(
        string memberId,
        long expectedVersion,
        ComplimentaryAccess complimentary,
        DateTime now,
        IClientSessionHandle session,
        CancellationToken cancellationToken);

    /// <summary>Ends current complimentary access; <c>false</c> when the member has none.</summary>
    Task<bool> EndComplimentaryAsync(string memberId, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken);

    Task<MemberDocument?> FindByIdAsync(string memberId, IClientSessionHandle session, CancellationToken cancellationToken);

    Task SetBusinessPlanUntilAsync(string memberId, DateTime? until, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>
    /// Applies a billing event's <paramref name="changes"/> unless the member already applied a later event (by
    /// <paramref name="occurredAt"/>, then <paramref name="sequence"/>) or is being deleted; <c>false</c> when nothing was written.
    /// </summary>
    Task<bool> ApplySubscriptionEventAsync(
        string memberId,
        DateTime occurredAt,
        long sequence,
        UpdateDefinition<MemberDocument> changes,
        DateTime now,
        IClientSessionHandle session,
        CancellationToken cancellationToken);

    /// <summary>Replaces the subscription state (local seed only, for the demo accounts).</summary>
    Task SetSubscriptionAsync(
        string memberId, SubscriptionState subscription, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>Sets <c>deletionRequestedAt</c> (resolution answers 401 <c>account_deleted</c> from then on); <c>false</c> when already set or missing.</summary>
    Task<bool> MarkDeletionRequestedAsync(string memberId, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken);

    /// <summary>Writes the subject's tombstone (a still-valid token can't recreate the member) and deletes the member; idempotent.</summary>
    Task DeleteWithTombstoneAsync(
        string memberId, string authSubject, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken);
}

internal sealed class MembersRepository(IMongoDatabase database) : IMembersRepository
{
    private static readonly FilterDefinitionBuilder<MemberDocument> Filter = Builders<MemberDocument>.Filter;
    private static readonly UpdateDefinitionBuilder<MemberDocument> Update = Builders<MemberDocument>.Update;

    internal static readonly ProjectionDefinition<MemberDocument> AccessFields = Builders<MemberDocument>.Projection
        .Exclude(m => m.Id)
        .Include(m => m.PublicId)
        .Include(m => m.Email)
        .Include(m => m.EmailVerified)
        .Include(m => m.DisplayName)
        .Include(m => m.IsAdmin)
        .Include(m => m.Subscription)
        .Include(m => m.TrialUsed)
        .Include(m => m.Complimentary)
        .Include(m => m.DeletionRequestedAt);

    private readonly IMongoCollection<MemberDocument> _members =
        database.GetCollection<MemberDocument>(MembersCollections.Members);

    private readonly IMongoCollection<DeletedSubjectDocument> _deletedSubjects =
        database.GetCollection<DeletedSubjectDocument>(MembersCollections.DeletedSubjects);

    public async Task<MemberDocument?> FindForAccessAsync(string authSubject, CancellationToken cancellationToken) =>
        await _members.Find(m => m.AuthSubject == authSubject)
            .Project<MemberDocument>(AccessFields)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<MemberDocument?> FindByIdAsync(string memberId, CancellationToken cancellationToken) =>
        await _members.Find(m => m.PublicId == memberId).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<MemberDocument>> FindManyAsync(IReadOnlyCollection<string> memberIds, CancellationToken cancellationToken)
    {
        if (memberIds.Count == 0)
        {
            return [];
        }

        return await _members.Find(Filter.In(m => m.PublicId, memberIds))
            .SortBy(m => m.PublicId)
            .Limit(memberIds.Count)
            .ToListAsync(cancellationToken);
    }

    public Task<bool> IsDeletedSubjectAsync(string authSubject, CancellationToken cancellationToken) =>
        _deletedSubjects.Find(d => d.AuthSubject == authSubject).AnyAsync(cancellationToken);

    public Task InsertAsync(MemberDocument member, IClientSessionHandle session, CancellationToken cancellationToken) =>
        _members.InsertOneAsync(session, member, cancellationToken: cancellationToken);

    public async Task<bool> RefreshProfileAsync(
        MemberDocument member, ProfileClaims claims, DateTime now, CancellationToken cancellationToken)
    {
        var changes = new List<UpdateDefinition<MemberDocument>>();
        if (claims.Email is { } email && email != member.Email)
        {
            member.Email = email;
            member.EmailLower = SearchKey.Normalize(email);
            member.EmailExact = MemberDocument.ExactKey(email);
            changes.Add(Update.Set(m => m.Email, email));
            changes.Add(Update.Set(m => m.EmailLower, member.EmailLower));
            changes.Add(Update.Set(m => m.EmailExact, member.EmailExact));
        }

        if (claims.EmailVerified is { } verified && verified != member.EmailVerified)
        {
            member.EmailVerified = verified;
            changes.Add(Update.Set(m => m.EmailVerified, verified));
        }

        if (claims.DisplayName is { } name && name != member.DisplayName)
        {
            member.DisplayName = name;
            member.NameKey = SearchKey.Normalize(name);
            changes.Add(Update.Set(m => m.DisplayName, name));
            changes.Add(Update.Set(m => m.NameKey, member.NameKey));
        }

        if (changes.Count == 0)
        {
            return false;
        }

        member.UpdatedAt = now;
        changes.Add(Update.Set(m => m.UpdatedAt, now));
        changes.Add(Update.Inc(m => m.Version, 1));
        await _members.UpdateOneAsync(m => m.PublicId == member.PublicId, Update.Combine(changes), cancellationToken: cancellationToken);
        return true;
    }

    public async Task<bool> SetAdminAsync(
        string memberId, bool isAdmin, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken)
    {
        var result = await _members.UpdateOneAsync(
            session,
            m => m.PublicId == memberId,
            Update.Set(m => m.IsAdmin, isAdmin).Set(m => m.UpdatedAt, now).Inc(m => m.Version, 1),
            cancellationToken: cancellationToken);
        return result.MatchedCount > 0;
    }

    public Task<bool> AnyAdminAsync(CancellationToken cancellationToken) =>
        _members.Find(m => m.IsAdmin == true).AnyAsync(cancellationToken);

    public async Task<IReadOnlyList<string>> FindVerifiedIdsByEmailAsync(string email, int limit, CancellationToken cancellationToken)
    {
        var emailExact = MemberDocument.ExactKey(email);
        return await _members.Find(m => m.EmailExact == emailExact && m.EmailVerified && m.DeletionRequestedAt == null)
            .SortBy(m => m.PublicId)
            .Limit(limit)
            .Project(m => m.PublicId)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> SetComplimentaryAsync(
        string memberId,
        long expectedVersion,
        ComplimentaryAccess complimentary,
        DateTime now,
        IClientSessionHandle session,
        CancellationToken cancellationToken)
    {
        var result = await _members.UpdateOneAsync(
            session,
            m => m.PublicId == memberId && m.Version == expectedVersion,
            Update.Set(m => m.Complimentary, complimentary).Set(m => m.UpdatedAt, now).Inc(m => m.Version, 1),
            cancellationToken: cancellationToken);
        return result.ModifiedCount > 0;
    }

    public async Task<bool> EndComplimentaryAsync(string memberId, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken)
    {
        var result = await _members.UpdateOneAsync(
            session,
            m => m.PublicId == memberId && m.Complimentary!.Until > now,
            Update.Set(m => m.Complimentary, null).Set(m => m.UpdatedAt, now).Inc(m => m.Version, 1),
            cancellationToken: cancellationToken);
        return result.ModifiedCount > 0;
    }

    public async Task<MemberDocument?> FindByIdAsync(string memberId, IClientSessionHandle session, CancellationToken cancellationToken) =>
        await _members.Find(session, m => m.PublicId == memberId).FirstOrDefaultAsync(cancellationToken);

    public Task SetBusinessPlanUntilAsync(
        string memberId, DateTime? until, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken) =>
        _members.UpdateOneAsync(
            session,
            m => m.PublicId == memberId,
            Update.Set(m => m.BusinessPlanUntil, until).Set(m => m.UpdatedAt, now).Inc(m => m.Version, 1),
            cancellationToken: cancellationToken);

    public async Task<bool> ApplySubscriptionEventAsync(
        string memberId,
        DateTime occurredAt,
        long sequence,
        UpdateDefinition<MemberDocument> changes,
        DateTime now,
        IClientSessionHandle session,
        CancellationToken cancellationToken)
    {
        var newer = Filter.Eq(m => m.SubscriptionEventAt, null)
            | Filter.Lt(m => m.SubscriptionEventAt, occurredAt)
            | (Filter.Eq(m => m.SubscriptionEventAt, occurredAt) & Filter.Lt(m => m.SubscriptionEventSequence, sequence));
        var filter = Filter.Eq(m => m.PublicId, memberId) & Filter.Eq(m => m.DeletionRequestedAt, null) & newer;
        var update = Update.Combine(
            changes,
            Update.Set(m => m.SubscriptionEventAt, occurredAt)
                .Set(m => m.SubscriptionEventSequence, sequence)
                .Set(m => m.UpdatedAt, now)
                .Inc(m => m.Version, 1));
        var result = await _members.UpdateOneAsync(session, filter, update, cancellationToken: cancellationToken);
        return result.ModifiedCount > 0;
    }

    public Task SetSubscriptionAsync(
        string memberId, SubscriptionState subscription, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken) =>
        _members.UpdateOneAsync(
            session,
            m => m.PublicId == memberId,
            Update.Set(m => m.Subscription, subscription).Set(m => m.TrialUsed, true).Set(m => m.UpdatedAt, now).Inc(m => m.Version, 1),
            cancellationToken: cancellationToken);

    public async Task<bool> MarkDeletionRequestedAsync(
        string memberId, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken)
    {
        var result = await _members.UpdateOneAsync(
            session,
            m => m.PublicId == memberId && m.DeletionRequestedAt == null,
            Update.Set(m => m.DeletionRequestedAt, now).Set(m => m.UpdatedAt, now).Inc(m => m.Version, 1),
            cancellationToken: cancellationToken);
        return result.ModifiedCount > 0;
    }

    public async Task DeleteWithTombstoneAsync(
        string memberId, string authSubject, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken)
    {
        await _deletedSubjects.UpdateOneAsync(
            session,
            d => d.AuthSubject == authSubject,
            Builders<DeletedSubjectDocument>.Update.Set(d => d.DeletedAt, now),
            new UpdateOptions { IsUpsert = true },
            cancellationToken);
        await _members.DeleteOneAsync(session, m => m.PublicId == memberId, cancellationToken: cancellationToken);
    }
}
