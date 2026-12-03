using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Features.Roles;
using ClubLibertador.Api.Modules.Members.Public;

namespace ClubLibertador.Api.Modules.Members.Features.Admin;

internal static class AdminErrorCodes
{
    public const string ComplimentaryNotFound = "complimentary_not_found";
    public const string ConcurrentUpdate = "concurrent_update";
    public const string CannotRevokeOwnAdmin = "cannot_revoke_own_admin";
}

/// <summary>Admin operations on members: complimentary access (paid subscriptions untouched, DEC-001) and the admin role.</summary>
internal sealed class AdminMembersService(
    IMembersRepository members,
    AdminRoleService roles,
    AuditLog audit,
    IMongoUnitOfWork unitOfWork,
    BusinessEntitlementSync businessEntitlement,
    TimeProvider timeProvider)
{
    public async Task<AdminMemberDetail> GetAsync(string memberId, CancellationToken cancellationToken)
    {
        var member = await FindAsync(memberId, cancellationToken);
        return AdminMemberMapper.ToDetail(member, timeProvider.GetUtcNow());
    }

    /// <summary>Extends complimentary access by calendar months from the later of now and its current end.</summary>
    public async Task<AdminMemberDetail> GrantComplimentaryAsync(
        string memberId, ComplimentaryRequest request, string actorMemberId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var member = await FindAsync(memberId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        var from = member.Complimentary is { } current && current.Until > now.UtcDateTime
            ? new DateTimeOffset(DateTime.SpecifyKind(current.Until, DateTimeKind.Utc))
            : now;
        if (!UpperSnakeNames.TryParse<PlanCode>(request.Plan, out var plan))
        {
            throw new ArgumentException("The plan must be validated before granting.", nameof(request));
        }

        var complimentary = new ComplimentaryAccess
        {
            Plan = plan,
            Until = BusinessTime.AddMonths(from, request.Months!.Value).UtcDateTime,
            GrantedBy = actorMemberId,
        };

        var written = false;
        await unitOfWork.RunAsync(
            async session =>
            {
                written = await members.SetComplimentaryAsync(memberId, member.Version, complimentary, now.UtcDateTime, session, cancellationToken);
                if (written)
                {
                    await businessEntitlement.SyncAsync(memberId, now.UtcDateTime, session, cancellationToken);
                }
            },
            cancellationToken);
        if (!written)
        {
            throw new ConflictException(AdminErrorCodes.ConcurrentUpdate, "The member changed meanwhile. Reload and try again.");
        }

        audit.Record(AuditActions.ComplimentaryGranted, actorMemberId, memberId);
        return await GetAsync(memberId, cancellationToken);
    }

    public async Task EndComplimentaryAsync(string memberId, string actorMemberId, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var ended = false;
        await unitOfWork.RunAsync(
            async session =>
            {
                ended = await members.EndComplimentaryAsync(memberId, now, session, cancellationToken);
                if (ended)
                {
                    await businessEntitlement.SyncAsync(memberId, now, session, cancellationToken);
                }
            },
            cancellationToken);
        if (!ended)
        {
            await FindAsync(memberId, cancellationToken);
            throw new NotFoundException(AdminErrorCodes.ComplimentaryNotFound, "The member has no complimentary access.");
        }

        audit.Record(AuditActions.ComplimentaryEnded, actorMemberId, memberId);
    }

    public async Task SetAdminAsync(string memberId, bool isAdmin, string actorMemberId, CancellationToken cancellationToken)
    {
        if (!isAdmin && string.Equals(memberId, actorMemberId, StringComparison.Ordinal))
        {
            throw new ConflictException(AdminErrorCodes.CannotRevokeOwnAdmin, "Admins can't revoke their own admin role.");
        }

        if (!await roles.SetAsync(memberId, isAdmin, actorMemberId, cancellationToken))
        {
            throw MemberNotFound();
        }
    }

    private async Task<MemberDocument> FindAsync(string memberId, CancellationToken cancellationToken) =>
        await members.FindByIdAsync(memberId, cancellationToken) ?? throw MemberNotFound();

    private static NotFoundException MemberNotFound() => new(MembersErrorCodes.MemberNotFound, "Member not found.");
}

internal static class AdminMemberMapper
{
    public static AdminMemberSummary ToSummary(MemberDocument member, DateTimeOffset now)
    {
        var entitlement = EntitlementRule.Evaluate(member, now);
        return new AdminMemberSummary(
            member.PublicId,
            member.Email,
            member.DisplayName,
            entitlement.EffectivePlan,
            entitlement.Entitled,
            member.Subscription?.Status,
            MeService.Utc(member.Complimentary?.Until),
            member.IsAdmin,
            MeService.Utc(member.CreatedAt));
    }

    public static AdminMemberDetail ToDetail(MemberDocument member, DateTimeOffset now)
    {
        var summary = ToSummary(member, now);
        return new AdminMemberDetail(
            summary.Id,
            summary.Email,
            summary.DisplayName,
            summary.Plan,
            summary.Entitled,
            summary.SubscriptionStatus,
            summary.ComplimentaryUntil,
            summary.IsAdmin,
            summary.CreatedAt,
            member.Subscription is { } s
                ? new MeSubscription(s.Status, s.Plan, MeService.Utc(s.TrialEndsAt), MeService.Utc(s.PausedUntil), MeService.Utc(s.PaidThrough), MeService.Utc(s.AccessUntil))
                : null,
            member.Complimentary is { } c ? new AdminComplimentary(c.Plan, MeService.Utc(c.Until), c.GrantedBy) : null,
            member.TrialUsed,
            member.EmailVerified);
    }
}
