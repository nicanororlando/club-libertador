using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;

namespace ClubLibertador.Api.Modules.Members.Features.Roles;

/// <summary>
/// Grants or revokes the admin role: the database flag (read on every request, so it applies at once) and
/// <see cref="AdminRoleChanged"/> in the same transaction, whose handler syncs Auth0 <c>app_metadata.admin</c>.
/// </summary>
internal sealed class AdminRoleService(
    IMembersRepository members,
    IMongoUnitOfWork unitOfWork,
    IOutbox outbox,
    TimeProvider timeProvider,
    AuditLog audit)
{
    /// <summary>Sets the role; <c>false</c> when the member doesn't exist.</summary>
    public async Task<bool> SetAsync(string memberId, bool isAdmin, string actorMemberId, CancellationToken cancellationToken)
    {
        var found = false;
        await unitOfWork.RunAsync(
            async session =>
            {
                found = await members.SetAdminAsync(memberId, isAdmin, timeProvider.GetUtcNow().UtcDateTime, session, cancellationToken);
                if (found)
                {
                    await outbox.AddAsync(new AdminRoleChanged(memberId, isAdmin), session, cancellationToken);
                }
            },
            cancellationToken);

        if (found)
        {
            audit.Record(isAdmin ? AuditActions.AdminRoleGranted : AuditActions.AdminRoleRevoked, actorMemberId, memberId);
        }

        return found;
    }
}

/// <summary>Copies the member's current admin flag to Auth0 (idempotent; the current flag wins over the event's).</summary>
internal sealed partial class AdminRoleChangedHandler(
    IMembersRepository members,
    IAuth0ManagementClient auth0,
    ILogger<AdminRoleChangedHandler> logger) : IEventHandler<AdminRoleChanged>
{
    public async Task HandleAsync(AdminRoleChanged domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        var member = await members.FindByIdAsync(domainEvent.MemberId, cancellationToken);
        if (member is null)
        {
            return;
        }

        if (!await auth0.SetAdminAsync(member.AuthSubject, member.IsAdmin, cancellationToken))
        {
            LogUnknownIdentity(logger, member.PublicId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Auth0 has no user for the member; admin role not synced; MemberId={MemberId}")]
    private static partial void LogUnknownIdentity(ILogger logger, string memberId);
}
