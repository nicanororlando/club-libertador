using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ClubLibertador.Api.Modules.Members.Features.Account;

/// <summary>The typed confirmation the web sends: <c>{ "confirm": "ELIMINAR" }</c>.</summary>
public sealed record DeleteAccountRequest(string? Confirm)
{
    public const string Confirmation = "ELIMINAR";
}

internal static class AccountErrorCodes
{
    public const string ConfirmationRequired = "confirmation_required";
    public const string DeletionInProgress = "deletion_in_progress";
}

/// <summary>
/// Self-service account deletion (spec 10): marks the member (401 <c>account_deleted</c> from the next request on), records the deletion
/// and publishes <see cref="MemberDeletionRequested"/> in one transaction; <see cref="MemberDeletionRequestedHandler"/> does the erasing.
/// </summary>
internal sealed partial class AccountDeletionService(
    IMembersRepository members,
    IMemberDeletionsRepository deletions,
    IMongoUnitOfWork unitOfWork,
    IOutbox outbox,
    TimeProvider timeProvider,
    ILogger<AccountDeletionService> logger)
{
    public async Task RequestAsync(string memberId, string authSubject, DeleteAccountRequest? request, CancellationToken cancellationToken)
    {
        if (!string.Equals(request?.Confirm, DeleteAccountRequest.Confirmation, StringComparison.Ordinal))
        {
            throw new BadRequestException(
                AccountErrorCodes.ConfirmationRequired, $"Confirm the deletion with {{ \"confirm\": \"{DeleteAccountRequest.Confirmation}\" }}.");
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var marked = false;
        await unitOfWork.RunAsync(
            async session =>
            {
                marked = await members.MarkDeletionRequestedAsync(memberId, now, session, cancellationToken);
                if (!marked)
                {
                    return;
                }

                await deletions.InsertAsync(
                    new MemberDeletionDocument { MemberId = memberId, AuthSubject = authSubject, RequestedAt = now }, session, cancellationToken);
                await outbox.AddAsync(new MemberDeletionRequested(memberId), session, cancellationToken);
            },
            cancellationToken);

        if (!marked)
        {
            throw new ConflictException(AccountErrorCodes.DeletionInProgress, "The account deletion is already in progress.");
        }

        LogRequested(logger, memberId);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Account deletion requested; MemberId={MemberId}")]
    private static partial void LogRequested(ILogger logger, string memberId);
}

/// <summary>
/// Erases a member, in order and idempotently, recording each step in <c>memberDeletions</c>: every <see cref="IPersonalDataSource"/>,
/// then the identity provider's user (Auth0, or the local one with DevAuth), then the tombstone, the member document and
/// <see cref="MemberDeleted"/> in one transaction. A failing step throws, so the outbox retries it (finished steps are skipped); after the
/// last retry the outbox logs an error and counts <c>club_api.outbox.handler_failures</c> (runbook <c>docs/runbooks/account-deletion.md</c>).
/// </summary>
internal sealed partial class MemberDeletionRequestedHandler(
    IMemberDeletionsRepository deletions,
    IEnumerable<IPersonalDataSource> sources,
    IAuth0ManagementClient identityAdmin,
    IMembersRepository members,
    IMongoUnitOfWork unitOfWork,
    IOutbox outbox,
    TimeProvider timeProvider,
    ILogger<MemberDeletionRequestedHandler> logger) : IEventHandler<MemberDeletionRequested>
{
    public const string IdentityStep = "auth0";
    public const string MemberStep = "member";

    public async Task HandleAsync(MemberDeletionRequested domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var memberId = domainEvent.MemberId;
        var deletion = await deletions.FindAsync(memberId, cancellationToken);
        if (deletion is null || deletion.CompletedAt is not null)
        {
            return;
        }

        foreach (var source in sources.OrderBy(s => s.Name, StringComparer.Ordinal))
        {
            await RunStepAsync(deletion, source.Name, () => source.EraseAsync(memberId, cancellationToken), cancellationToken);
        }

        await RunStepAsync(deletion, IdentityStep, () => DeleteIdentityAsync(deletion, cancellationToken), cancellationToken);

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var hadBusinessPlan = (await members.FindByIdAsync(memberId, cancellationToken))?.BusinessPlanUntil is not null;
        await unitOfWork.RunAsync(
            async session =>
            {
                await members.DeleteWithTombstoneAsync(memberId, deletion.AuthSubject, now, session, cancellationToken);
                await deletions.CompleteAsync(memberId, MemberStep, now, session, cancellationToken);
                await outbox.AddAsync(new MemberDeleted(memberId), session, cancellationToken);
                if (hadBusinessPlan)
                {
                    await outbox.AddAsync(new BusinessEntitlementChanged(memberId, null), session, cancellationToken);
                }
            },
            cancellationToken);
        LogCompleted(logger, memberId);
    }

    private async Task RunStepAsync(MemberDeletionDocument deletion, string step, Func<Task> run, CancellationToken cancellationToken)
    {
        if (deletion.IsDone(step))
        {
            return;
        }

        await run();
        await deletions.MarkStepDoneAsync(deletion.MemberId, step, timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
    }

    private async Task DeleteIdentityAsync(MemberDeletionDocument deletion, CancellationToken cancellationToken)
    {
        if (!await identityAdmin.DeleteUserAsync(deletion.AuthSubject, cancellationToken))
        {
            LogIdentityAlreadyGone(logger, deletion.MemberId);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Account deletion completed; MemberId={MemberId}")]
    private static partial void LogCompleted(ILogger logger, string memberId);

    [LoggerMessage(Level = LogLevel.Information, Message = "The identity provider had no user for the deleted member; MemberId={MemberId}")]
    private static partial void LogIdentityAlreadyGone(ILogger logger, string memberId);
}

internal static class AccountEndpoints
{
    public const string ExportFileName = "club-libertador-datos.json";

    public static IEndpointRouteBuilder MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/users/me")
            .WithTags("Members")
            .RequireAuthorization(Policies.MemberUnverified)
            .ProducesErrors(StatusCodes.Status401Unauthorized, StatusCodes.Status429TooManyRequests);

        group.MapGet("/export", ExportAsync)
            .WithName("exportMyData")
            .WithSummary("Downloads everything the club holds about the member as a JSON file (3 per hour)")
            .RequireRateLimit(RateLimitPolicies.AccountExport)
            .ProducesErrors(StatusCodes.Status503ServiceUnavailable);

        group.MapDelete(string.Empty, DeleteAsync)
            .WithName("deleteMyAccount")
            .WithSummary("Deletes the account: cancels the subscription and erases or anonymizes the member's data (3 per hour)")
            .WithOptionalJsonBody<DeleteAccountRequest>()
            .RequireRateLimit(RateLimitPolicies.AccountDeletion)
            .ProducesErrors(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status503ServiceUnavailable);

        return app;
    }

    private static async Task<Ok<PersonalDataExport>> ExportAsync(
        ICurrentUser user, PersonalDataExporter exporter, HttpResponse response, CancellationToken cancellationToken)
    {
        var export = await exporter.ExportAsync(user.MemberId!, cancellationToken);
        response.Headers.ContentDisposition = $"attachment; filename=\"{ExportFileName}\"";
        return TypedResults.Ok(export);
    }

    private static async Task<Accepted> DeleteAsync(
        HttpRequest request, ICurrentUser user, AccountDeletionService service, CancellationToken cancellationToken)
    {
        var body = await OptionalJsonBody.ReadAsync<DeleteAccountRequest>(request, cancellationToken);
        await service.RequestAsync(user.MemberId!, user.AuthSubject!, body, cancellationToken);
        return TypedResults.Accepted((string?)null);
    }
}
