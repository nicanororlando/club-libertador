using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Media;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;
using ClubLibertador.Api.Modules.Catalog.Features.Categories;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using ClubLibertador.Api.Modules.Catalog.Public;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Catalog.Features.Admin;

internal static class AdminCatalogErrorCodes
{
    public const string AlreadySuspended = "business_already_suspended";
    public const string AlreadyActive = "business_already_active";
}

/// <summary>
/// Admin moderation of businesses (spec 16): edits reuse the owner's service without the owner filter (and also on suspended businesses);
/// suspension and reactivation change the business, its promotions' <c>business.suspended</c> and the outbox in one transaction.
/// </summary>
internal sealed class AdminBusinessesService(
    IBusinessesRepository businesses,
    ICategoriesRepository categories,
    IPromotionsRepository promotions,
    BusinessesService owners,
    IOutbox outbox,
    IMongoUnitOfWork unitOfWork,
    CatalogAudit audit,
    TimeProvider timeProvider)
{

    public async Task<AdminBusinessResponse> GetAsync(string businessId, CancellationToken cancellationToken)
    {
        var business = await FindAsync(businessId, cancellationToken);
        var category = await categories.FindAsync(business.CategoryId, cancellationToken);
        return AdminCatalogMapper.ToResponse(business, category?.Name ?? string.Empty, timeProvider.GetUtcNow().UtcDateTime);
    }

    public async Task<AdminBusinessResponse> UpdateAsync(
        string businessId, BusinessRequest request, string actorMemberId, CancellationToken cancellationToken)
    {
        var current = await FindAsync(businessId, cancellationToken);
        var (updated, categoryName) = await owners.UpdateProfileAsync(current, request, cancellationToken);
        audit.Record(CatalogAuditActions.BusinessUpdated, actorMemberId, CatalogAudit.Business, businessId);
        return AdminCatalogMapper.ToResponse(updated, categoryName, timeProvider.GetUtcNow().UtcDateTime);
    }

    public async Task<AdminBusinessResponse> SuspendAsync(
        string businessId, string reason, string actorMemberId, CancellationToken cancellationToken)
    {
        var now = StoredTime.UtcNow(timeProvider);
        var suspended = await ChangeStatusAsync(
            businessId,
            session => businesses.SuspendAsync(businessId, reason.Trim(), actorMemberId, now, session, cancellationToken),
            suspended: true,
            new BusinessSuspended(businessId),
            cancellationToken)
            ?? throw await NotChangedAsync(businessId, AdminCatalogErrorCodes.AlreadySuspended, "The business is already suspended.", cancellationToken);
        audit.Record(CatalogAuditActions.BusinessSuspended, actorMemberId, CatalogAudit.Business, businessId);
        return await ToResponseAsync(suspended, cancellationToken);
    }

    public async Task<AdminBusinessResponse> ActivateAsync(string businessId, string actorMemberId, CancellationToken cancellationToken)
    {
        var now = StoredTime.UtcNow(timeProvider);
        var activated = await ChangeStatusAsync(
            businessId,
            session => businesses.ActivateAsync(businessId, now, session, cancellationToken),
            suspended: false,
            new BusinessActivated(businessId),
            cancellationToken)
            ?? throw await NotChangedAsync(businessId, AdminCatalogErrorCodes.AlreadyActive, "The business is already active.", cancellationToken);
        audit.Record(CatalogAuditActions.BusinessActivated, actorMemberId, CatalogAudit.Business, businessId);
        return await ToResponseAsync(activated, cancellationToken);
    }

    /// <summary>The status change, the promotions' copy and the event in one transaction; <c>null</c> when the business wasn't in the expected status.</summary>
    private async Task<BusinessDocument?> ChangeStatusAsync<TEvent>(
        string businessId,
        Func<IClientSessionHandle, Task<BusinessDocument?>> change,
        bool suspended,
        TEvent domainEvent,
        CancellationToken cancellationToken)
        where TEvent : IDomainEvent
    {
        BusinessDocument? changed = null;
        try
        {
            await unitOfWork.RunAsync(
                async session =>
                {
                    changed = await change(session);
                    if (changed is null)
                    {
                        return;
                    }

                    await promotions.SetBusinessSuspendedAsync(businessId, suspended, session, cancellationToken);
                    await outbox.AddAsync(domainEvent, session, cancellationToken);
                },
                cancellationToken);
        }
        catch (DependencyUnavailableException exception) when (exception.Code == MongoUnitOfWork.BusyCode)
        {
            throw new ConflictException(BusinessErrorCodes.ConcurrentUpdate, "The business changed meanwhile. Reload and try again.");
        }

        return changed;
    }

    private async Task<ApiException> NotChangedAsync(string businessId, string code, string description, CancellationToken cancellationToken)
    {
        await FindAsync(businessId, cancellationToken);
        return new ConflictException(code, description);
    }

    private async Task<AdminBusinessResponse> ToResponseAsync(BusinessDocument business, CancellationToken cancellationToken)
    {
        var category = await categories.FindAsync(business.CategoryId, cancellationToken);
        return AdminCatalogMapper.ToResponse(business, category?.Name ?? string.Empty, timeProvider.GetUtcNow().UtcDateTime);
    }

    private async Task<BusinessDocument> FindAsync(string businessId, CancellationToken cancellationToken) =>
        await businesses.FindAsync(businessId, cancellationToken)
            ?? throw new NotFoundException(BusinessErrorCodes.NotFound, "Business not found.");
}

/// <summary>
/// Admin moderation of promotions (spec 16): every write goes through <see cref="PromotionsService"/> as <see cref="PromotionEditor.Admin"/>,
/// so the one-active-per-business index, the image checks and "touch the parent" are the owner's rules; the owner stays the owner.
/// </summary>
internal sealed class AdminPromotionsService(
    IBusinessesRepository businesses,
    IPromotionsRepository promotions,
    PromotionsService service,
    CatalogAudit audit,
    TimeProvider timeProvider)
{
    public async Task<AdminPromotionResponse> GetAsync(string promotionId, CancellationToken cancellationToken) =>
        ToResponse(await FindAsync(promotionId, cancellationToken));

    public async Task<AdminPromotionResponse> CreateAsync(
        AdminPromotionCreateRequest request, string actorMemberId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var business = await businesses.FindAsync(request.BusinessId!, cancellationToken)
            ?? throw new NotFoundException(BusinessErrorCodes.NotFound, "Business not found.");
        if (business.Status == BusinessStatus.Suspended)
        {
            throw new ConflictException(BusinessErrorCodes.Suspended, "The business is suspended; reactivate it first.");
        }

        var promotion = await service.CreateForAsync(
            business, new PromotionRequest(request.Title, request.Description, request.ExpiresAt, request.RedemptionLimit), PromotionEditor.Admin, cancellationToken);
        audit.Record(CatalogAuditActions.PromotionCreated, actorMemberId, CatalogAudit.Promotion, promotion.PublicId);
        return ToResponse(promotion);
    }

    public async Task<AdminPromotionResponse> UpdateAsync(
        string promotionId, PromotionRequest request, string actorMemberId, CancellationToken cancellationToken)
    {
        var promotion = await FindCurrentAsync(promotionId, cancellationToken);
        await service.UpdateContentAsync(promotion, request, PromotionEditor.Admin, cancellationToken);
        audit.Record(CatalogAuditActions.PromotionUpdated, actorMemberId, CatalogAudit.Promotion, promotionId);
        return ToResponse(promotion);
    }

    public async Task DeleteAsync(string promotionId, string actorMemberId, CancellationToken cancellationToken)
    {
        var promotion = await FindAsync(promotionId, cancellationToken);
        await service.DeleteAsync(promotion, PromotionEditor.Admin, cancellationToken);
        audit.Record(CatalogAuditActions.PromotionDeleted, actorMemberId, CatalogAudit.Promotion, promotionId);
    }

    public async Task<UploadTicket> CreateUploadTicketAsync(string promotionId, string actorMemberId, CancellationToken cancellationToken)
    {
        var promotion = await FindCurrentAsync(promotionId, cancellationToken);
        var ticket = await service.CreateUploadTicketAsync(promotion, cancellationToken);
        audit.Record(CatalogAuditActions.PromotionImageUploadIssued, actorMemberId, CatalogAudit.Promotion, promotionId);
        return ticket;
    }

    public async Task<PromotionImageResponse> ConfirmImageAsync(
        string promotionId, string storageId, string actorMemberId, CancellationToken cancellationToken)
    {
        var promotion = await FindCurrentAsync(promotionId, cancellationToken);
        var image = await service.ConfirmImageAsync(promotion, storageId, PromotionEditor.Admin, cancellationToken);
        audit.Record(CatalogAuditActions.PromotionImageSet, actorMemberId, CatalogAudit.Promotion, promotionId);
        return image;
    }

    internal AdminPromotionResponse ToResponse(PromotionDocument promotion) =>
        AdminCatalogMapper.ToResponse(service.ToResponse(promotion, StoredTime.UtcNow(timeProvider)), promotion);

    /// <summary>Any promotion that wasn't deleted (404 <c>promotion_not_found</c> otherwise).</summary>
    private async Task<PromotionDocument> FindAsync(string promotionId, CancellationToken cancellationToken)
    {
        var promotion = await promotions.FindAsync(promotionId, cancellationToken);
        return promotion is null || promotion.Status == PromotionStatus.Deleted
            ? throw new NotFoundException(PromotionErrorCodes.NotFound, "Promotion not found.")
            : promotion;
    }

    /// <summary>A promotion still active and not expired; an ended one can't be edited (409 <c>promotion_not_active</c>).</summary>
    private async Task<PromotionDocument> FindCurrentAsync(string promotionId, CancellationToken cancellationToken)
    {
        var promotion = await FindAsync(promotionId, cancellationToken);
        return promotion.IsCurrent(StoredTime.UtcNow(timeProvider))
            ? promotion
            : throw new ConflictException(PromotionErrorCodes.NotActive, "The promotion already ended; publish a new one instead.");
    }
}

internal static class AdminCatalogMapper
{
    public static AdminBusinessResponse ToResponse(BusinessDocument business, string categoryName, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(business);
        var owner = BusinessesService.ToResponse(business, categoryName, now);
        return new AdminBusinessResponse(
            owner.Id,
            owner.Name,
            owner.CategoryId,
            owner.CategoryName,
            owner.Address,
            owner.Phone,
            owner.Hours,
            owner.Status,
            owner.Visible,
            owner.CreatedAt,
            owner.UpdatedAt,
            business.OwnerMemberId,
            Utc(business.OwnerBusinessPlanUntil),
            business.SuspendedReason,
            Utc(business.SuspendedAt));
    }

    public static AdminPromotionResponse ToResponse(OwnPromotionResponse owner, PromotionDocument promotion)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(promotion);
        return new AdminPromotionResponse(
            owner.Id,
            owner.Title,
            owner.Description,
            owner.ImageUrl,
            owner.ExpiresAt,
            owner.Status,
            owner.ViewCount,
            owner.CreatedAt,
            owner.UpdatedAt,
            owner.LastEditedByAdmin,
            promotion.BusinessId,
            promotion.Business.Name,
            owner.RedemptionLimit);
    }

    private static DateTimeOffset? Utc(DateTime? value) => value is { } v ? PromotionsService.Utc(v) : null;
}
