using ClubLibertador.Api.Infrastructure.Http;

namespace ClubLibertador.Api.Modules.Catalog.Features.Admin;

/// <summary>Admin writes to the catalog (spec 16), logged to the <c>Audit</c> category with opaque ids only (no names or content).</summary>
internal sealed partial class CatalogAudit(ILoggerFactory loggerFactory, IHttpContextAccessor httpContextAccessor)
{
    public const string Category = "Audit";
    public const string Business = "business";
    public const string Promotion = "promotion";

    private readonly ILogger _logger = loggerFactory.CreateLogger(Category);

    public void Record(string action, string actorMemberId, string targetType, string targetId)
    {
        var correlationId = CorrelationId.Get(httpContextAccessor.HttpContext) ?? "none";
        LogAction(_logger, action, actorMemberId, targetType, targetId, correlationId);
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Audit {Action}; ActorMemberId={ActorMemberId} TargetType={TargetType} TargetId={TargetId} CorrelationId={CorrelationId}")]
    private static partial void LogAction(
        ILogger logger, string action, string actorMemberId, string targetType, string targetId, string correlationId);
}

internal static class CatalogAuditActions
{
    public const string BusinessUpdated = "business_updated";
    public const string BusinessSuspended = "business_suspended";
    public const string BusinessActivated = "business_activated";
    public const string PromotionCreated = "promotion_created";
    public const string PromotionUpdated = "promotion_updated";
    public const string PromotionDeleted = "promotion_deleted";
    public const string PromotionImageUploadIssued = "promotion_image_upload_issued";
    public const string PromotionImageSet = "promotion_image_set";
}
