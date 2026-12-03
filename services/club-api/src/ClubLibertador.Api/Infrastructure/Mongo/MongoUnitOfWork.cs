using System.Security.Cryptography;
using ClubLibertador.Api.Common;
using MongoDB.Driver;

namespace ClubLibertador.Api.Infrastructure.Mongo;

/// <summary>Runs work inside one MongoDB transaction.</summary>
public interface IMongoUnitOfWork
{
    /// <summary>
    /// Commits the work, retrying the whole transaction on <c>TransientTransactionError</c> (write conflicts) up to
    /// <see cref="MongoUnitOfWork.MaxAttempts"/> attempts with bounded exponential backoff and jitter; when every attempt conflicts it throws
    /// <see cref="DependencyUnavailableException"/> (503 <c>service_busy</c>), never a 500.
    /// </summary>
    Task RunAsync(Func<IClientSessionHandle, Task> work, CancellationToken cancellationToken);
}

internal sealed partial class MongoUnitOfWork(
    IMongoClient client,
    ILogger<MongoUnitOfWork> logger,
    Func<TimeSpan, CancellationToken, Task>? delay = null) : IMongoUnitOfWork
{
    public const int MaxAttempts = 6;
    public const string BusyCode = "service_busy";

    /// <summary>The first retry waits up to this long; each later one doubles it, up to <see cref="MaxBackoff"/>.</summary>
    public static readonly TimeSpan BaseBackoff = TimeSpan.FromMilliseconds(20);

    public static readonly TimeSpan MaxBackoff = TimeSpan.FromMilliseconds(500);

    private const string TransientTransactionError = "TransientTransactionError";
    private const string UnknownTransactionCommitResult = "UnknownTransactionCommitResult";

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    public async Task RunAsync(Func<IClientSessionHandle, Task> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);

        for (var attempt = 1; ; attempt++)
        {
            using var session = await client.StartSessionAsync(cancellationToken: cancellationToken);
            session.StartTransaction();
            try
            {
                await work(session);
                await CommitAsync(session, cancellationToken);
                return;
            }
            catch (MongoException exception) when (exception.HasErrorLabel(TransientTransactionError))
            {
                await AbortQuietlyAsync(session);
                if (attempt >= MaxAttempts)
                {
                    LogGaveUp(logger, attempt);
                    throw Busy(exception);
                }

                LogTransientRetry(logger, attempt);
                await _delay(Backoff(attempt), cancellationToken);
            }
        }
    }

    /// <summary>
    /// The wait before retry <paramref name="attempt"/> + 1: half of the exponential step (<see cref="BaseBackoff"/> × 2^(attempt − 1),
    /// capped at <see cref="MaxBackoff"/>) plus a random share of the other half, so conflicting writers spread out instead of colliding again.
    /// </summary>
    internal static TimeSpan Backoff(int attempt, double? jitter = null)
    {
        var step = Math.Min(MaxBackoff.TotalMilliseconds, BaseBackoff.TotalMilliseconds * Math.Pow(2, attempt - 1));
        var share = jitter ?? RandomNumberGenerator.GetInt32(1_000) / 1_000d;
        return TimeSpan.FromMilliseconds((step / 2) + (step / 2 * share));
    }

    private static async Task CommitAsync(IClientSessionHandle session, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await session.CommitTransactionAsync(cancellationToken);
                return;
            }
            catch (MongoException exception) when (exception.HasErrorLabel(UnknownTransactionCommitResult))
            {
                if (attempt >= MaxAttempts)
                {
                    throw Busy(exception);
                }
            }
        }
    }

    private static DependencyUnavailableException Busy(Exception cause) =>
        new(BusyCode, "The service is busy. Try again in a moment.", cause);

    private static async Task AbortQuietlyAsync(IClientSessionHandle session)
    {
        if (!session.IsInTransaction)
        {
            return;
        }

        try
        {
            await session.AbortTransactionAsync(CancellationToken.None);
        }
        catch (MongoException)
        {
            // The server discards an unfinished transaction anyway; the retry starts a new session.
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Transient transaction error on attempt {Attempt}; retrying")]
    private static partial void LogTransientRetry(ILogger logger, int attempt);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Transaction still conflicting after {Attempts} attempts; answering 503")]
    private static partial void LogGaveUp(ILogger logger, int attempts);
}
