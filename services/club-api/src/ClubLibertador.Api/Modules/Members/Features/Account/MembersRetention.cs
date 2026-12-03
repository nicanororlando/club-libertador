using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.Retention;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Members.Features.Account;

/// <summary>
/// Makes account deletions finish (spec 10, spec 22): a deletion still incomplete 24 hours after the request (the outbox gave up, or a step
/// keeps failing) is published again as <see cref="MemberDeletionRequested"/> (its handler is idempotent and skips finished steps), with a
/// warning log for the alert; a member whose deletion was requested over 30 days ago and still exists is purged the same way, recreating a
/// missing deletion record first, with an error log. Deletion records and tombstones expire by TTL (400 and 31 days).
/// </summary>
internal sealed partial class MembersRetentionJob(
    IMongoDatabase database,
    IMongoUnitOfWork unitOfWork,
    IOutbox outbox,
    ILogger<MembersRetentionJob> logger) : IRetentionJob
{
    public static readonly TimeSpan RetryAfter = TimeSpan.FromHours(24);
    public static readonly TimeSpan PurgeAfter = TimeSpan.FromDays(30);

    private readonly IMongoCollection<MemberDeletionDocument> _deletions =
        database.GetCollection<MemberDeletionDocument>(MembersCollections.MemberDeletions);

    private readonly IMongoCollection<MemberDocument> _members = database.GetCollection<MemberDocument>(MembersCollections.Members);

    public string Name => "members";

    public async Task<IReadOnlyList<RetentionCount>> RunAsync(RetentionRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var overdue = await RecordOverdueAsync(run, cancellationToken);
        var retried = await RetryIncompleteAsync(run, cancellationToken);
        return [new RetentionCount("deletions_overdue", overdue), new RetentionCount("deletions_retried", retried)];
    }

    /// <summary>Members marked for deletion over 30 days ago: ensures each has a deletion record, so the retry below purges them.</summary>
    private async Task<long> RecordOverdueAsync(RetentionRun run, CancellationToken cancellationToken)
    {
        var cutoff = (run.Now - PurgeAfter).UtcDateTime;
        var after = ObjectId.Empty;
        long overdue = 0;
        while (run.HasTime)
        {
            var batch = await _members
                .Find(m => m.DeletionRequestedAt < cutoff && m.Id > after)
                .SortBy(m => m.Id)
                .Limit(RetentionRun.BatchSize)
                .Project(m => new { m.Id, m.PublicId, m.AuthSubject, m.DeletionRequestedAt })
                .ToListAsync(cancellationToken);
            foreach (var member in batch)
            {
                await _deletions.UpdateOneAsync(
                    d => d.MemberId == member.PublicId,
                    Builders<MemberDeletionDocument>.Update
                        .SetOnInsert(d => d.AuthSubject, member.AuthSubject)
                        .SetOnInsert(d => d.RequestedAt, member.DeletionRequestedAt!.Value)
                        .SetOnInsert(d => d.Steps, []),
                    new UpdateOptions { IsUpsert = true },
                    cancellationToken);
                LogOverdue(logger, member.PublicId);
            }

            overdue += batch.Count;
            if (batch.Count < RetentionRun.BatchSize)
            {
                break;
            }

            after = batch[^1].Id;
        }

        return overdue;
    }

    private async Task<long> RetryIncompleteAsync(RetentionRun run, CancellationToken cancellationToken)
    {
        var cutoff = (run.Now - RetryAfter).UtcDateTime;
        var after = ObjectId.Empty;
        long retried = 0;
        while (run.HasTime)
        {
            var batch = await _deletions
                .Find(d => d.CompletedAt == null && d.RequestedAt < cutoff && d.Id > after)
                .SortBy(d => d.Id)
                .Limit(RetentionRun.BatchSize)
                .Project(d => new { d.Id, d.MemberId })
                .ToListAsync(cancellationToken);
            if (batch.Count > 0)
            {
                await unitOfWork.RunAsync(
                    async session =>
                    {
                        foreach (var deletion in batch)
                        {
                            await outbox.AddAsync(new MemberDeletionRequested(deletion.MemberId), session, cancellationToken);
                        }
                    },
                    cancellationToken);
                foreach (var deletion in batch)
                {
                    LogRetried(logger, deletion.MemberId);
                }
            }

            retried += batch.Count;
            if (batch.Count < RetentionRun.BatchSize)
            {
                break;
            }

            after = batch[^1].Id;
        }

        return retried;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Account deletion incomplete for more than 24 hours; retrying. MemberId={MemberId}")]
    private static partial void LogRetried(ILogger logger, string memberId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Account deletion overdue (requested over 30 days ago); purging. MemberId={MemberId}")]
    private static partial void LogOverdue(ILogger logger, string memberId);
}
