using ClubLibertador.Api.Infrastructure;
using ClubLibertador.Api.Infrastructure.Jobs;
using ClubLibertador.Api.Modules.Members.Features.Members;
using Microsoft.Extensions.Options;

namespace ClubLibertador.Api.Modules.Members.Features.Roles;

public sealed class AdminBootstrapOptions
{
    /// <summary><c>BOOTSTRAP_ADMIN_EMAIL</c>: the verified member made admin while no admin exists.</summary>
    public string? Email { get; set; }

    internal static void Configure(AdminBootstrapOptions options, IConfiguration configuration) =>
        options.Email = ConfigurationAliases.Get(configuration, "Members:BootstrapAdminEmail", "BOOTSTRAP_ADMIN_EMAIL");
}

/// <summary>
/// While no admin exists, grants admin to the one verified member whose email is exactly <c>BOOTSTRAP_ADMIN_EMAIL</c> ignoring case
/// (none when several match), at startup and every 5 minutes, on the instance holding the job lock.
/// </summary>
internal sealed partial class AdminBootstrapJob(
    IOptions<AdminBootstrapOptions> options,
    IMembersRepository members,
    AdminRoleService roles,
    IJobLock jobLock,
    TimeProvider timeProvider,
    ILogger<AdminBootstrapJob> logger) : BackgroundService
{
    public const string LockName = "admin-bootstrap";
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(options.Value.Email))
        {
            return;
        }

        using var timer = new PeriodicTimer(Interval, timeProvider);
        do
        {
            await RunOnceAsync(stoppingToken);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>One pass; returns the member id made admin, or <c>null</c>.</summary>
    internal async Task<string?> RunOnceAsync(CancellationToken cancellationToken)
    {
        var email = options.Value.Email;
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        try
        {
            if (!await jobLock.TryAcquireAsync(LockName, Lease, cancellationToken))
            {
                return null;
            }

            try
            {
                return await GrantAsync(email, cancellationToken);
            }
            finally
            {
                await jobLock.ReleaseAsync(LockName, CancellationToken.None);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogFailed(logger, exception);
            return null;
        }
    }

    private async Task<string?> GrantAsync(string email, CancellationToken cancellationToken)
    {
        if (await members.AnyAdminAsync(cancellationToken))
        {
            return null;
        }

        var matches = await members.FindVerifiedIdsByEmailAsync(email, limit: 2, cancellationToken);
        if (matches.Count > 1)
        {
            LogAmbiguous(logger, string.Join(',', matches));
            return null;
        }

        if (matches.Count == 0)
        {
            return null;
        }

        await roles.SetAsync(matches[0], isAdmin: true, AuditLog.SystemActor, cancellationToken);
        return matches[0];
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Admin bootstrap pass failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Admin bootstrap skipped: more than one verified member has the bootstrap email; MemberIds={MemberIds}")]
    private static partial void LogAmbiguous(ILogger logger, string memberIds);
}
