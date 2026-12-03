using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Modules.Members.Features.Members;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Members.Features.Account;

/// <summary>
/// Removes the identity subject from deletions completed before <see cref="IMemberDeletionsRepository.CompleteAsync"/> did it; the ones
/// still running keep it for their retries. One update: the collection only holds the deletions of the last 400 days.
/// </summary>
internal sealed class CompletedDeletionSubjectMigration : IMigration
{
    public string Id => "members-005-completed-deletion-subject";

    public Task UpAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var filter = Builders<MemberDeletionDocument>.Filter;
        return database.GetCollection<MemberDeletionDocument>(MembersCollections.MemberDeletions).UpdateManyAsync(
            filter.Ne(d => d.CompletedAt, null) & filter.Exists(d => d.AuthSubject),
            Builders<MemberDeletionDocument>.Update.Unset(d => d.AuthSubject),
            cancellationToken: cancellationToken);
    }
}
