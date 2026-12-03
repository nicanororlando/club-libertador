using ClubLibertador.Api.Common;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Features.Preferences;
using ClubLibertador.Api.Modules.Members.Public;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Members.Features.Account;

/// <summary>Everything the club holds about a member: one section per module that stores personal data (Ley 25.326, right of access).</summary>
public sealed record PersonalDataExport(DateTimeOffset GeneratedAt, IReadOnlyDictionary<string, object> Sections);

/// <summary>The members module's section of the export.</summary>
public sealed record MemberDataExport(
    string Id,
    string Email,
    bool EmailVerified,
    string DisplayName,
    bool IsAdmin,
    bool TrialUsed,
    MeSubscription? Subscription,
    MeComplimentary? Complimentary,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    PreferencesResponse? Preferences = null);

/// <summary>Calls every registered <see cref="IPersonalDataSource"/> (members never references the other modules).</summary>
internal sealed class PersonalDataExporter(IEnumerable<IPersonalDataSource> sources, TimeProvider timeProvider)
{
    private readonly IPersonalDataSource[] _sources = [.. sources.OrderBy(s => s.Name, StringComparer.Ordinal)];

    public async Task<PersonalDataExport> ExportAsync(string memberId, CancellationToken cancellationToken)
    {
        var sections = new SortedDictionary<string, object>(StringComparer.Ordinal);
        foreach (var source in _sources)
        {
            if (await source.ExportAsync(memberId, cancellationToken) is { } data)
            {
                sections[source.Name] = data;
            }
        }

        return new PersonalDataExport(timeProvider.GetUtcNow(), sections);
    }
}

/// <summary>
/// The member document. Erasing does nothing here: the deletion's last step deletes the member itself, after the other modules and the
/// identity provider, because those steps still need it.
/// </summary>
internal sealed class MembersPersonalDataSource(IMembersRepository members) : IPersonalDataSource
{
    public string Name => "members";

    public async Task<object?> ExportAsync(string memberId, CancellationToken cancellationToken)
    {
        var member = await members.FindByIdAsync(memberId, cancellationToken);
        if (member is null)
        {
            return null;
        }

        return new MemberDataExport(
            member.PublicId,
            member.Email,
            member.EmailVerified,
            member.DisplayName,
            member.IsAdmin,
            member.TrialUsed,
            member.Subscription is { } s
                ? new MeSubscription(s.Status, s.Plan, MeService.Utc(s.TrialEndsAt), MeService.Utc(s.PausedUntil), MeService.Utc(s.PaidThrough), MeService.Utc(s.AccessUntil))
                : null,
            member.Complimentary is { } c ? new MeComplimentary(c.Plan, MeService.Utc(c.Until)) : null,
            MeService.Utc(member.CreatedAt),
            MeService.Utc(member.UpdatedAt),
            member.Preferences is { } preferences ? PreferencesService.ToResponse(preferences) : null);
    }

    public Task EraseAsync(string memberId, CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// An account deletion in progress or done: which steps finished, kept 400 days after completion as proof of deletion (the member id and
/// the dates; the identity subject is removed when it completes).
/// </summary>
internal sealed class MemberDeletionDocument
{
    public ObjectId Id { get; set; }

    public string MemberId { get; set; } = string.Empty;

    /// <summary>
    /// Kept only while the deletion runs, for the identity step and the tombstone (retries need it);
    /// <see cref="IMemberDeletionsRepository.CompleteAsync"/> removes it, because a social sign-in's subject embeds the provider's account id.
    /// </summary>
    public string AuthSubject { get; set; } = string.Empty;

    public DateTime RequestedAt { get; set; }

    public List<DeletionStep> Steps { get; set; } = [];

    public DateTime? CompletedAt { get; set; }

    public bool IsDone(string step) => Steps.Exists(s => s.Name == step);
}

internal sealed class DeletionStep
{
    public string Name { get; set; } = string.Empty;

    public DateTime DoneAt { get; set; }
}

internal interface IMemberDeletionsRepository
{
    Task InsertAsync(MemberDeletionDocument deletion, IClientSessionHandle session, CancellationToken cancellationToken);

    Task<MemberDeletionDocument?> FindAsync(string memberId, CancellationToken cancellationToken);

    /// <summary>Records <paramref name="step"/> once.</summary>
    Task MarkStepDoneAsync(string memberId, string step, DateTime now, CancellationToken cancellationToken);

    /// <summary>Records the last step and <c>completedAt</c>, and removes the identity subject.</summary>
    Task CompleteAsync(string memberId, string step, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken);
}

internal sealed class MemberDeletionsRepository(IMongoDatabase database) : IMemberDeletionsRepository
{
    private static readonly FilterDefinitionBuilder<MemberDeletionDocument> Filter = Builders<MemberDeletionDocument>.Filter;
    private static readonly UpdateDefinitionBuilder<MemberDeletionDocument> Update = Builders<MemberDeletionDocument>.Update;

    private readonly IMongoCollection<MemberDeletionDocument> _deletions =
        database.GetCollection<MemberDeletionDocument>(MembersCollections.MemberDeletions);

    public Task InsertAsync(MemberDeletionDocument deletion, IClientSessionHandle session, CancellationToken cancellationToken) =>
        _deletions.InsertOneAsync(session, deletion, cancellationToken: cancellationToken);

    public async Task<MemberDeletionDocument?> FindAsync(string memberId, CancellationToken cancellationToken) =>
        await _deletions.Find(d => d.MemberId == memberId).FirstOrDefaultAsync(cancellationToken);

    public Task MarkStepDoneAsync(string memberId, string step, DateTime now, CancellationToken cancellationToken) =>
        _deletions.UpdateOneAsync(
            NotDone(memberId, step),
            Update.Push(d => d.Steps, new DeletionStep { Name = step, DoneAt = now }),
            cancellationToken: cancellationToken);

    public Task CompleteAsync(string memberId, string step, DateTime now, IClientSessionHandle session, CancellationToken cancellationToken) =>
        _deletions.UpdateOneAsync(
            session,
            NotDone(memberId, step),
            Update.Push(d => d.Steps, new DeletionStep { Name = step, DoneAt = now }).Set(d => d.CompletedAt, now).Unset(d => d.AuthSubject),
            cancellationToken: cancellationToken);

    private static FilterDefinition<MemberDeletionDocument> NotDone(string memberId, string step) =>
        Filter.Eq(d => d.MemberId, memberId) & Filter.Not(Filter.ElemMatch(d => d.Steps, s => s.Name == step));
}
