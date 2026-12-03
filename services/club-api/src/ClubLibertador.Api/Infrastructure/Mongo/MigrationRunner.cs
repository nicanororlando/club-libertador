using System.Text.RegularExpressions;
using ClubLibertador.Api.Infrastructure.Jobs;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace ClubLibertador.Api.Infrastructure.Mongo;

internal sealed class MigrationRecord
{
    public ObjectId Id { get; set; }

    [BsonElement("id")]
    public string MigrationId { get; set; } = string.Empty;

    public DateTime AppliedAt { get; set; }
}

/// <summary>Applies pending <see cref="IMigration"/>s once, in id order, under the <c>migrations</c> job lock.</summary>
internal sealed partial class MigrationRunner(
    IMongoDatabase database,
    IEnumerable<IMigration> migrations,
    IJobLock jobLock,
    TimeProvider timeProvider,
    ILogger<MigrationRunner> logger)
{
    public const string LockName = "migrations";
    internal static readonly TimeSpan Lease = TimeSpan.FromMinutes(5);
    internal static readonly TimeSpan LockRetryDelay = TimeSpan.FromSeconds(1);
    internal const int LockAttempts = 120;

    private readonly IMongoCollection<MigrationRecord> _records =
        database.GetCollection<MigrationRecord>(InfrastructureCollections.Migrations);

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var ordered = Validate(migrations);
        if (ordered.Count == 0)
        {
            return 0;
        }

        await AcquireLockAsync(cancellationToken);
        try
        {
            var applied = 0;
            foreach (var migration in ordered)
            {
                if (await IsAppliedAsync(migration.Id, cancellationToken))
                {
                    continue;
                }

                await migration.UpAsync(database, cancellationToken);
                await _records.InsertOneAsync(
                    new MigrationRecord { MigrationId = migration.Id, AppliedAt = timeProvider.GetUtcNow().UtcDateTime },
                    cancellationToken: cancellationToken);
                LogApplied(logger, migration.Id);
                applied++;
            }

            return applied;
        }
        finally
        {
            await jobLock.ReleaseAsync(LockName, CancellationToken.None);
        }
    }

    internal static List<IMigration> Validate(IEnumerable<IMigration> migrations)
    {
        var ordered = migrations.OrderBy(m => m.Id, StringComparer.Ordinal).ToList();
        foreach (var migration in ordered)
        {
            if (!IdPattern().IsMatch(migration.Id))
            {
                throw new InvalidOperationException($"Migration id '{migration.Id}' must match {{module}}-{{nnn}}-{{name}}.");
            }
        }

        var duplicate = ordered.GroupBy(m => m.Id, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        return duplicate is null
            ? ordered
            : throw new InvalidOperationException($"Migration id '{duplicate.Key}' is registered more than once.");
    }

    private async Task AcquireLockAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < LockAttempts; attempt++)
        {
            if (await jobLock.TryAcquireAsync(LockName, Lease, cancellationToken))
            {
                return;
            }

            await Task.Delay(LockRetryDelay, timeProvider, cancellationToken);
        }

        throw new InvalidOperationException("Another instance holds the migrations lock; startup aborted.");
    }

    private Task<bool> IsAppliedAsync(string id, CancellationToken cancellationToken) =>
        _records.Find(r => r.MigrationId == id).AnyAsync(cancellationToken);

    [GeneratedRegex("^[a-z]+-[0-9]{3}-[a-z0-9-]+$")]
    private static partial Regex IdPattern();

    [LoggerMessage(Level = LogLevel.Information, Message = "Applied migration {MigrationId}")]
    private static partial void LogApplied(ILogger logger, string migrationId);
}
