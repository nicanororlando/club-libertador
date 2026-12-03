using ClubLibertador.Api.Infrastructure.Http;

namespace ClubLibertador.Api.Modules.Members.Features.Roles;

/// <summary>Admin actions, logged to the <c>Audit</c> category with opaque ids only (no emails or names).</summary>
internal sealed partial class AuditLog(ILoggerFactory loggerFactory, IHttpContextAccessor httpContextAccessor)
{
    public const string Category = "Audit";
    public const string SystemActor = "system:bootstrap";
    public const string SeedActor = "system:seed";

    private readonly ILogger _logger = loggerFactory.CreateLogger(Category);

    public void Record(string action, string actorMemberId, string targetMemberId)
    {
        var correlationId = CorrelationId.Get(httpContextAccessor.HttpContext) ?? "none";
        LogAction(_logger, action, actorMemberId, targetMemberId, correlationId);
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Audit {Action}; ActorMemberId={ActorMemberId} TargetMemberId={TargetMemberId} CorrelationId={CorrelationId}")]
    private static partial void LogAction(ILogger logger, string action, string actorMemberId, string targetMemberId, string correlationId);
}

internal static class AuditActions
{
    public const string AdminRoleGranted = "admin_role_granted";
    public const string AdminRoleRevoked = "admin_role_revoked";
    public const string ComplimentaryGranted = "complimentary_granted";
    public const string ComplimentaryEnded = "complimentary_ended";
}
