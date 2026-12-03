using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Jobs;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Substitutes;
using Microsoft.AspNetCore.Http.HttpResults;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Infrastructure.Seed;

public sealed record SeedContributorResult(string Name, int Created);

public sealed record SeedResponse(IReadOnlyList<SeedContributorResult> Contributors);

/// <summary>A contributor's marker in <c>seedRuns</c>: the version that ran, and the ids it published for later contributors.</summary>
internal sealed class SeedRunDocument
{
    public ObjectId Id { get; set; }

    public string Contributor { get; set; } = string.Empty;

    public int Version { get; set; }

    public DateTime RanAt { get; set; }

    public int Created { get; set; }

    public List<SeedIdDocument> Ids { get; set; } = [];
}

internal sealed class SeedIdDocument
{
    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;
}

internal sealed class SeedIndexes : IIndexDefinitions
{
    public Task EnsureAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        return database.GetCollection<BsonDocument>(InfrastructureCollections.SeedRuns).Indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(
                Builders<BsonDocument>.IndexKeys.Ascending("contributor"),
                new CreateIndexOptions { Name = "contributor_unique", Unique = true }),
            cancellationToken: cancellationToken);
    }
}

/// <summary>Runs every <see cref="ISeedContributor"/> in order under the <c>seed</c> job lock, skipping those already at their version.</summary>
internal sealed partial class SeedRunner(
    IMongoDatabase database,
    IEnumerable<ISeedContributor> contributors,
    IJobLock jobLock,
    TimeProvider timeProvider,
    ILogger<SeedRunner> logger)
{
    public const string LockName = "seed";
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(10);

    private readonly IMongoCollection<SeedRunDocument> _runs = database.GetCollection<SeedRunDocument>(InfrastructureCollections.SeedRuns);

    /// <summary>Each demo contributor's created count, or <c>null</c> when another run holds the lock.</summary>
    public Task<IReadOnlyList<SeedContributorResult>?> RunAsync(CancellationToken cancellationToken) =>
        RunAsync(SeedProfiles.Demo, cancellationToken);

    /// <summary>Each of <paramref name="profile"/>'s contributors' created count, or <c>null</c> when another run holds the lock.</summary>
    public async Task<IReadOnlyList<SeedContributorResult>?> RunAsync(string profile, CancellationToken cancellationToken)
    {
        if (!await jobLock.TryAcquireAsync(LockName, Lease, cancellationToken))
        {
            return null;
        }

        try
        {
            var ids = new Dictionary<string, string>(StringComparer.Ordinal);
            var results = new List<SeedContributorResult>();
            foreach (var contributor in contributors.Where(c => c.Profile == profile).OrderBy(c => c.Order).ThenBy(c => c.Name, StringComparer.Ordinal))
            {
                results.Add(new SeedContributorResult(contributor.Name, await RunOneAsync(contributor, ids, cancellationToken)));
            }

            return results;
        }
        finally
        {
            await jobLock.ReleaseAsync(LockName, CancellationToken.None);
        }
    }

    private async Task<int> RunOneAsync(ISeedContributor contributor, Dictionary<string, string> ids, CancellationToken cancellationToken)
    {
        var marker = await _runs.Find(r => r.Contributor == contributor.Name).FirstOrDefaultAsync(cancellationToken);
        if (marker is not null && marker.Version == contributor.Version)
        {
            foreach (var id in marker.Ids)
            {
                ids[id.Key] = id.Value;
            }

            return 0;
        }

        var now = timeProvider.GetUtcNow();
        var context = new SeedContext(now, ids);
        var created = await contributor.SeedAsync(context, cancellationToken);
        await _runs.UpdateOneAsync(
            r => r.Contributor == contributor.Name,
            Builders<SeedRunDocument>.Update
                .Set(r => r.Version, contributor.Version)
                .Set(r => r.RanAt, now.UtcDateTime)
                .Set(r => r.Created, created)
                .Set(r => r.Ids, [.. context.Published.Select(p => new SeedIdDocument { Key = p.Key, Value = p.Value })]),
            new UpdateOptions { IsUpsert = true },
            cancellationToken);
        LogRan(logger, contributor.Name, contributor.Version, created);
        return created;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Seed contributor ran; Contributor={Contributor} Version={Version} Created={Created}")]
    private static partial void LogRan(ILogger logger, string contributor, int version, int created);
}

/// <summary>
/// <c>POST /api/v1/admin/seed</c> (admin): synthetic data for demos and tests. Registered and mapped only in <c>Development</c> (local) and
/// <c>N2a</c>; elsewhere the route doesn't exist (404) and <c>seedRuns</c> is never written. Excluded from the OpenAPI contract, which
/// describes the production API.
/// </summary>
public static class SeedRegistration
{
    public const string N2aEnvironment = "N2a";
    public const string Path = "/api/v1/admin/seed";
    public const string InProgress = "seed_in_progress";
    public const string OnStartupKey = "Seed:OnStartup";
    public const string ProfileParameter = "profile";

    public static bool IsAllowed(IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        return environment.IsDevelopment() || environment.IsEnvironment(N2aEnvironment);
    }

    /// <summary>Whether the seed runs at startup: only locally (Development with the local identity provider) and <c>Seed:OnStartup</c>.</summary>
    public static bool RunsOnStartup(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        return environment.IsDevelopment()
            && configuration.GetValue<bool>(OnStartupKey)
            && configuration.GetValue<bool>(DevSubstitutes.DevAuthKey);
    }

    public static IServiceCollection AddClubSeed(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        if (IsAllowed(environment))
        {
            services.AddSingleton<IIndexDefinitions, SeedIndexes>();
            services.AddSingleton<SeedRunner>();
            services.AddOptions<CapacityOptions>()
                .Bind(configuration.GetSection(CapacityOptions.SectionName))
                .Validate(CapacityOptions.IsValid, "Seed:Capacity volumes must be positive, with businesses ≤ members and promotions ≤ businesses.")
                .ValidateOnStart();
        }

        if (RunsOnStartup(configuration, environment))
        {
            services.AddHostedService<SeedOnStartup>();
        }

        return services;
    }

    public static WebApplication MapSeedEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (IsAllowed(app.Environment))
        {
            app.MapPost(Path, RunAsync)
                .WithTags("Admin seed")
                .WithName("runSeed")
                .WithSummary("Creates the synthetic demo data (or ?profile=capacity, spec 23) once (local and n2a only)")
                .RequireAuthorization(Policies.Admin)
                .ExcludeFromDescription();
        }

        return app;
    }

    private static async Task<Ok<ApiResponse<SeedResponse>>> RunAsync(string? profile, SeedRunner runner, CancellationToken cancellationToken)
    {
        profile ??= SeedProfiles.Demo;
        if (!SeedProfiles.All.Contains(profile, StringComparer.Ordinal))
        {
            throw new FluentValidation.ValidationException(
                [new FluentValidation.Results.ValidationFailure(ProfileParameter, $"The profile must be one of: {string.Join(", ", SeedProfiles.All)}.")]);
        }

        var results = await runner.RunAsync(profile, cancellationToken)
            ?? throw new ConflictException(InProgress, "Another seed run is in progress. Try again later.");
        return TypedResults.Ok(ApiResponse.Of(new SeedResponse(results)));
    }
}

/// <summary>
/// Runs the seed once at startup, after indexes, migrations and reference data (registered after <c>MongoStartupInitializer</c>), so the demo
/// accounts sign in right after <c>dotnet run</c>, the admin one already an admin. Idempotent; a failure is logged and doesn't stop the app.
/// </summary>
internal sealed partial class SeedOnStartup(SeedRunner runner, ILogger<SeedOnStartup> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            var results = await runner.RunAsync(cancellationToken);
            var created = results?.Sum(r => r.Created);
            LogDone(logger, created);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogFailed(logger, exception);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Startup seed done; Created={Created}")]
    private static partial void LogDone(ILogger logger, int? created);

    [LoggerMessage(Level = LogLevel.Error, Message = "Startup seed failed; run POST /api/v1/admin/seed to retry")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
