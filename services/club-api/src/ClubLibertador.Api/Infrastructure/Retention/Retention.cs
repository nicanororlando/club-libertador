using System.Diagnostics.Metrics;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Jobs;
using ClubLibertador.Api.Infrastructure.Observability;
using ClubLibertador.Api.Infrastructure.Seed;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ClubLibertador.Api.Infrastructure.Retention;

/// <summary>How many records one retention job deleted or anonymized with one action (for example <c>anonymized</c>).</summary>
public sealed record RetentionCount(string Action, long Count);

public sealed record RetentionJobResult(string Job, IReadOnlyList<RetentionCount> Counts, bool Failed);

public sealed record RetentionRunResponse(IReadOnlyList<RetentionJobResult> Jobs);

/// <summary>
/// One module's share of the retention policy (<c>security.md</c> §3, spec 22): selects records past their period in batches of
/// <see cref="RetentionRun.BatchSize"/> while <see cref="RetentionRun.HasTime"/>, and deletes or anonymizes them. Idempotent: selection is by
/// age, so a run cut short by its time budget resumes the next night.
/// </summary>
public interface IRetentionJob
{
    /// <summary>A stable name, the <c>retention.job</c> tag of the metrics.</summary>
    string Name { get; }

    Task<IReadOnlyList<RetentionCount>> RunAsync(RetentionRun run, CancellationToken cancellationToken);
}

/// <summary>One job's run: "now" and its time budget (<see cref="Budget"/>, measured on the injected clock).</summary>
public sealed class RetentionRun
{
    public const int BatchSize = 500;
    public static readonly TimeSpan Budget = TimeSpan.FromMinutes(5);

    private readonly Func<bool> _hasTime;

    public RetentionRun(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        Now = timeProvider.GetUtcNow();
        var started = timeProvider.GetTimestamp();
        _hasTime = () => timeProvider.GetElapsedTime(started) < Budget;
    }

    /// <summary>A run whose budget is decided by <paramref name="hasTime"/> (tests).</summary>
    internal RetentionRun(DateTimeOffset now, Func<bool> hasTime)
    {
        Now = now;
        _hasTime = hasTime;
    }

    public DateTimeOffset Now { get; }

    public bool HasTime => _hasTime();

    /// <summary>Runs <paramref name="batch"/> (which processes up to <see cref="BatchSize"/> records) until a short batch or the budget ends.</summary>
    public async Task<long> InBatchesAsync(Func<int, Task<int>> batch)
    {
        ArgumentNullException.ThrowIfNull(batch);
        long total = 0;
        while (HasTime)
        {
            var processed = await batch(BatchSize);
            total += processed;
            if (processed < BatchSize)
            {
                break;
            }
        }

        return total;
    }
}

internal sealed class RetentionMetrics(ClubApiMeter meter)
{
    private readonly Counter<long> _processed = meter.Meter.CreateCounter<long>(
        "retention_processed_total", description: "Records deleted or anonymized by the nightly retention jobs, by job and action");

    private readonly Counter<long> _failures = meter.Meter.CreateCounter<long>(
        "retention_job_failures_total", description: "Retention job runs that failed, by job");

    public void Processed(string job, RetentionCount count) =>
        _processed.Add(count.Count, new KeyValuePair<string, object?>("retention.job", job), new KeyValuePair<string, object?>("action", count.Action));

    public void Failed(string job) => _failures.Add(1, new KeyValuePair<string, object?>("retention.job", job));
}

/// <summary>
/// Runs every <see cref="IRetentionJob"/> once under the <c>retention</c> job lock (one instance per night), each with its own time budget; a
/// failing job is logged, counted (<c>retention_job_failures_total</c>, alerted) and doesn't stop the others.
/// </summary>
internal sealed partial class RetentionScheduler(
    IEnumerable<IRetentionJob> jobs,
    IJobLock jobLock,
    RetentionMetrics metrics,
    TimeProvider timeProvider,
    ILogger<RetentionScheduler> logger)
{
    public const string LockName = "retention";
    public static readonly TimeOnly RunAt = new(2, 30);
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(45);

    /// <summary>Each job's counts, or <c>null</c> when another instance holds the lock.</summary>
    public async Task<IReadOnlyList<RetentionJobResult>?> RunAsync(CancellationToken cancellationToken)
    {
        if (!await jobLock.TryAcquireAsync(LockName, Lease, cancellationToken))
        {
            return null;
        }

        try
        {
            var results = new List<RetentionJobResult>();
            foreach (var job in jobs.OrderBy(j => j.Name, StringComparer.Ordinal))
            {
                results.Add(await RunOneAsync(job, cancellationToken));
            }

            return results;
        }
        finally
        {
            await jobLock.ReleaseAsync(LockName, CancellationToken.None);
        }
    }

    private async Task<RetentionJobResult> RunOneAsync(IRetentionJob job, CancellationToken cancellationToken)
    {
        var started = timeProvider.GetTimestamp();
        try
        {
            var counts = await job.RunAsync(new RetentionRun(timeProvider), cancellationToken);
            foreach (var count in counts)
            {
                metrics.Processed(job.Name, count);
                LogProcessed(logger, job.Name, count.Action, count.Count);
            }

            var elapsed = timeProvider.GetElapsedTime(started);
            LogRan(logger, job.Name, (long)elapsed.TotalMilliseconds);
            return new RetentionJobResult(job.Name, counts, Failed: false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            metrics.Failed(job.Name);
            LogFailed(logger, exception, job.Name);
            return new RetentionJobResult(job.Name, [], Failed: true);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Retention job processed records; Job={Job} Action={Action} Count={Count}")]
    private static partial void LogProcessed(ILogger logger, string job, string action, long count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Retention job ran; Job={Job} DurationMs={DurationMs}")]
    private static partial void LogRan(ILogger logger, string job, long durationMs);

    [LoggerMessage(Level = LogLevel.Error, Message = "Retention job failed; Job={Job}")]
    private static partial void LogFailed(ILogger logger, Exception exception, string job);
}

/// <summary>Runs <see cref="RetentionScheduler"/> every night at 02:30 business time.</summary>
internal sealed partial class RetentionHostedService(RetentionScheduler scheduler, TimeProvider timeProvider, ILogger<RetentionHostedService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var now = timeProvider.GetUtcNow();
            await Task.Delay(BusinessTime.NextRun(now, RetentionScheduler.RunAt) - now, timeProvider, stoppingToken);
            try
            {
                await scheduler.RunAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Retention run failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}

/// <summary>
/// The nightly retention (spec 22). <c>POST /api/v1/admin/retention/run</c> (admin) runs it on demand to verify it, only in
/// <c>Development</c> and <c>N2a</c> (like the seed), excluded from the OpenAPI contract.
/// </summary>
public static class RetentionRegistration
{
    public const string Path = "/api/v1/admin/retention/run";
    public const string InProgress = "retention_in_progress";

    public static IServiceCollection AddClubRetention(this IServiceCollection services)
    {
        services.AddSingleton<RetentionMetrics>();
        services.AddSingleton<RetentionScheduler>();
        services.AddHostedService<RetentionHostedService>();
        return services;
    }

    public static WebApplication MapRetentionEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (SeedRegistration.IsAllowed(app.Environment))
        {
            app.MapPost(Path, RunAsync)
                .WithTags("Admin retention")
                .WithName("runRetention")
                .WithSummary("Runs the nightly retention jobs now (local and n2a only)")
                .RequireAuthorization(Policies.Admin)
                .ExcludeFromDescription();
        }

        return app;
    }

    private static async Task<Ok<ApiResponse<RetentionRunResponse>>> RunAsync(RetentionScheduler scheduler, CancellationToken cancellationToken)
    {
        var results = await scheduler.RunAsync(cancellationToken)
            ?? throw new ConflictException(InProgress, "A retention run is in progress. Try again later.");
        return TypedResults.Ok(ApiResponse.Of(new RetentionRunResponse(results)));
    }
}
