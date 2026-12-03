using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Media;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;
using ClubLibertador.Api.Modules.Catalog.Features.Categories;
using ClubLibertador.Api.Modules.Catalog.Public;
using FluentValidation;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Catalog.Features.Promotions;

/// <summary>The editable content of a promotion request, validated by <see cref="PromotionContentValidator{T}"/>.</summary>
public interface IPromotionContent
{
    string? Title { get; }

    string? Description { get; }

    DateTimeOffset? ExpiresAt { get; }

    /// <summary><c>NONE</c>, <c>ONCE_PER_DAY</c> or <c>ONCE_PER_PROMOTION</c> (spec 21); omitted = <c>NONE</c> on create, unchanged on edit.</summary>
    string? RedemptionLimit { get; }
}

/// <summary>A promotion's editable content; status, image and counters never come from the client.</summary>
public sealed record PromotionRequest(string? Title, string? Description, DateTimeOffset? ExpiresAt, string? RedemptionLimit = null)
    : IPromotionContent;

public sealed record OwnPromotionResponse(
    string Id,
    string Title,
    string Description,
    string? ImageUrl,
    DateTimeOffset ExpiresAt,
    PromotionStatus Status,
    long ViewCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    bool LastEditedByAdmin,
    RedemptionLimit RedemptionLimit);

/// <summary>Confirms the image uploaded with a ticket: <c>storageId</c> is the ticket's <c>fields.public_id</c>.</summary>
public sealed record PromotionImageRequest(string? StorageId);

public sealed record PromotionImageResponse(string ImageUrl);

internal static class PromotionErrorCodes
{
    public const string NotFound = "promotion_not_found";
    public const string AlreadyActive = "promotion_already_active";
    public const string ConcurrentUpdate = "concurrent_update";

    /// <summary>An admin edit of a promotion that already ended (spec 16).</summary>
    public const string NotActive = "promotion_not_active";
}

/// <summary>The content rules shared by the owner's and the admin's requests (spec 14, 16).</summary>
internal abstract class PromotionContentValidator<T> : AbstractValidator<T>
    where T : IPromotionContent
{
    protected PromotionContentValidator(TimeProvider timeProvider)
    {
        RuleFor(r => r.Title)
            .Must(title => title?.Trim().Length is >= PromotionDocument.TitleMinLength and <= PromotionDocument.TitleMaxLength)
            .WithMessage($"The title must have {PromotionDocument.TitleMinLength} to {PromotionDocument.TitleMaxLength} characters.");
        RuleFor(r => r.Description)
            .Must(description => description?.Trim().Length <= PromotionDocument.DescriptionMaxLength)
            .WithMessage($"The description must have up to {PromotionDocument.DescriptionMaxLength} characters.");
        RuleFor(r => r.ExpiresAt)
            .Must(expiresAt => expiresAt is { } value && value > timeProvider.GetUtcNow() && value <= timeProvider.GetUtcNow().AddYears(1))
            .WithMessage("The expiry must be in the future and at most one year away.");
        RuleFor(r => r.RedemptionLimit)
            .Must(limit => limit is null || RedemptionLimits.TryParse(limit, out _))
            .WithMessage($"redemptionLimit must be one of: {string.Join(", ", RedemptionLimits.Names)}");
    }
}

/// <summary>The API names of <see cref="RedemptionLimit"/> (<c>NONE</c>, <c>ONCE_PER_DAY</c>, <c>ONCE_PER_PROMOTION</c>).</summary>
internal static class RedemptionLimits
{
    public static IReadOnlyList<string> Names { get; } = [.. Enum.GetValues<RedemptionLimit>().Select(UpperSnakeNames.Of)];

    public static bool TryParse(string? name, out RedemptionLimit limit) => UpperSnakeNames.TryParse(name, out limit);
}

internal sealed class PromotionRequestValidator(TimeProvider timeProvider) : PromotionContentValidator<PromotionRequest>(timeProvider);

internal sealed class PromotionImageRequestValidator : AbstractValidator<PromotionImageRequest>
{
    public const int StorageIdMaxLength = 200;

    public PromotionImageRequestValidator() => RuleFor(r => r.StorageId).NotEmpty().MaximumLength(StorageIdMaxLength);
}

/// <summary>Who changes a promotion: its owner, or an admin acting for the business (spec 16), through the same rules.</summary>
internal enum PromotionEditor
{
    Owner,

    /// <summary>No owner filter; may fix the promotion of a suspended business, and the write marks it <c>lastEditedByAdmin</c>.</summary>
    Admin,
}

/// <summary>
/// The owner's promotion (spec 14): at most one active per business (unique partial index, DEC-001), on every plan. Every write runs in a
/// transaction that first "touches the parent" (increments the business's version only while it's active), so a suspension, a business edit
/// or a concurrent publish conflicts instead of racing; a suspended business answers 409 <c>business_suspended</c>. Admins (spec 16) use the
/// same writes with <see cref="PromotionEditor.Admin"/>.
/// </summary>
internal sealed partial class PromotionsService(
    IPromotionsRepository promotions,
    IImageUploadsRepository uploads,
    IBusinessesRepository businesses,
    ICategoriesRepository categories,
    ICategoryLocks categoryLocks,
    IImageStorage storage,
    IOutbox outbox,
    IMongoUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<PromotionsService> logger)
{

    public async Task<OwnPromotionResponse> GetMineAsync(string memberId, CancellationToken cancellationToken)
    {
        var business = await FindBusinessAsync(memberId, cancellationToken);
        var promotion = await promotions.FindLatestAsync(business.PublicId, cancellationToken) ?? throw NotFound();
        return ToResponse(promotion, Now());
    }

    public async Task<OwnPromotionResponse> CreateAsync(string memberId, PromotionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var business = await FindEditableBusinessAsync(memberId, cancellationToken);
        var promotion = await CreateForAsync(business, request, PromotionEditor.Owner, cancellationToken);
        return ToResponse(promotion, Now());
    }

    /// <summary>Publishes a promotion for <paramref name="business"/>, which must be active (409 <c>business_suspended</c>), for any editor.</summary>
    internal async Task<PromotionDocument> CreateForAsync(
        BusinessDocument business, PromotionRequest request, PromotionEditor editor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(business);
        ArgumentNullException.ThrowIfNull(request);
        var now = Now();
        var promotion = Apply(new PromotionDocument
        {
            PublicId = Guid.CreateVersion7(timeProvider.GetUtcNow()).ToString(),
            BusinessId = business.PublicId,
            OwnerMemberId = business.OwnerMemberId,
            Status = PromotionStatus.Active,
            LastEditedByAdmin = editor == PromotionEditor.Admin,
            CreatedAt = now,
            UpdatedAt = now,
        }, request);

        await RunAsync(
            async session =>
            {
                var current = await TouchBusinessAsync(business.PublicId, PromotionEditor.Owner, session, cancellationToken);
                var category = await categories.FindAsync(current.CategoryId, session, cancellationToken);
                await categoryLocks.EnterSharedAsync(current.CategoryId, session, cancellationToken);
                promotion.Business = PromotionBusiness.From(current, category?.Name ?? string.Empty);
                promotion.SearchText = PromotionDocument.SearchTextOf(promotion.TitleKey, current.Name);
                await promotions.EndIfExpiredAsync(business.PublicId, now, session, cancellationToken);
                if (!await promotions.TryInsertAsync(promotion, session, cancellationToken))
                {
                    throw AlreadyActive();
                }

                await outbox.AddAsync(
                    new PromotionPublished(promotion.PublicId, business.PublicId, promotion.Business.CategoryId), session, cancellationToken);
            },
            AlreadyActive,
            cancellationToken);

        return promotion;
    }

    public async Task<OwnPromotionResponse> UpdateAsync(string memberId, PromotionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var (_, promotion) = await FindCurrentAsync(memberId, cancellationToken);
        await UpdateContentAsync(promotion, request, PromotionEditor.Owner, cancellationToken);
        return ToResponse(promotion, Now());
    }

    /// <summary>Replaces title, description and expiry of <paramref name="promotion"/> if it is still at its version; updates it in place.</summary>
    internal async Task UpdateContentAsync(
        PromotionDocument promotion, PromotionRequest request, PromotionEditor editor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(promotion);
        ArgumentNullException.ThrowIfNull(request);
        var now = Now();
        var expectedVersion = promotion.Version;
        Apply(promotion, request);
        promotion.SearchText = PromotionDocument.SearchTextOf(promotion.TitleKey, promotion.Business.Name);
        promotion.LastEditedByAdmin = editor == PromotionEditor.Admin;
        await RunOnBusinessAsync(
            promotion.BusinessId,
            editor,
            session => promotions.UpdateContentAsync(promotion, expectedVersion, now, session, cancellationToken),
            cancellationToken);
        promotion.UpdatedAt = now;
        promotion.Version++;
    }

    public async Task DeleteAsync(string memberId, CancellationToken cancellationToken)
    {
        var (_, promotion) = await FindCurrentAsync(memberId, cancellationToken);
        await DeleteAsync(promotion, PromotionEditor.Owner, cancellationToken);
    }

    /// <summary>Marks the promotion deleted (kept for counts) if it is still at its version, then deletes its image.</summary>
    internal async Task DeleteAsync(PromotionDocument promotion, PromotionEditor editor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(promotion);
        await RunOnBusinessAsync(
            promotion.BusinessId,
            editor,
            session => promotions.MarkDeletedAsync(promotion.PublicId, promotion.Version, Now(), session, cancellationToken),
            cancellationToken);
        await DeleteImageQuietlyAsync(promotion.Image?.StorageId, cancellationToken);
    }

    public async Task<UploadTicket> CreateUploadTicketAsync(string memberId, CancellationToken cancellationToken)
    {
        var (_, promotion) = await FindCurrentAsync(memberId, cancellationToken);
        return await CreateUploadTicketAsync(promotion, cancellationToken);
    }

    /// <summary>A signed upload ticket for a new image of <paramref name="promotion"/>, recorded for its business and the promotion.</summary>
    internal async Task<UploadTicket> CreateUploadTicketAsync(PromotionDocument promotion, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(promotion);
        var now = timeProvider.GetUtcNow();
        var storageId = NewStorageId(promotion.PublicId);
        var ticket = storage.CreateUploadTicket(storageId, now);
        await uploads.InsertAsync(
            new ImageUploadDocument { StorageId = storageId, BusinessId = promotion.BusinessId, PromotionId = promotion.PublicId, IssuedAt = now.UtcDateTime },
            cancellationToken);
        return ticket;
    }

    public async Task<PromotionImageResponse> ConfirmImageAsync(string memberId, string storageId, CancellationToken cancellationToken)
    {
        var (_, promotion) = await FindCurrentAsync(memberId, cancellationToken);
        return await ConfirmImageAsync(promotion, storageId, PromotionEditor.Owner, cancellationToken);
    }

    /// <summary>
    /// Attaches the image uploaded with a ticket issued to this business for this promotion (single use, 15 minutes), after checking it in
    /// the storage (format, size, width, 16:9); a rejected image is deleted. The previous image is deleted once the new one is attached.
    /// </summary>
    internal async Task<PromotionImageResponse> ConfirmImageAsync(
        PromotionDocument promotion, string storageId, PromotionEditor editor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(promotion);
        var now = Now();
        var upload = await uploads.FindAsync(storageId, cancellationToken);
        if (upload is null || upload.BusinessId != promotion.BusinessId || upload.PromotionId != promotion.PublicId || upload.UsedAt is not null
            || upload.IssuedAt <= now - PromotionsIndexes.UploadLifetime)
        {
            throw InvalidImage("The upload ticket isn't valid for this promotion.");
        }

        var stored = await storage.FindAsync(storageId, cancellationToken) ?? throw InvalidImage("No image was uploaded with this ticket.");
        if (!ImageRules.IsAcceptable(stored))
        {
            await storage.DeleteAsync(storageId, cancellationToken);
            throw InvalidImage("The image must be a JPEG, PNG or WebP of up to 5 MB, at least 800 px wide, in 16:9.");
        }

        if (!await uploads.TryUseAsync(storageId, now, cancellationToken))
        {
            throw InvalidImage("The upload ticket was already used.");
        }

        return await AttachImageAsync(promotion, stored, editor, cancellationToken);
    }

    /// <summary>Sets the promotion's image (confirmed upload or the seed's sample) and deletes the previous one.</summary>
    public async Task<PromotionImageResponse> AttachImageAsync(
        PromotionDocument promotion, StoredImage stored, PromotionEditor editor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(promotion);
        ArgumentNullException.ThrowIfNull(stored);
        var url = storage.DeliveryUrl(stored.StorageId, ImageRules.DetailWidth);
        var image = new PromotionImage { StorageId = stored.StorageId, Url = url, Width = stored.Width, Height = stored.Height };
        var byAdmin = editor == PromotionEditor.Admin;
        try
        {
            await RunOnBusinessAsync(
                promotion.BusinessId,
                editor,
                session => promotions.SetImageAsync(promotion.PublicId, promotion.Version, image, byAdmin, Now(), session, cancellationToken),
                cancellationToken);
        }
        catch (ConflictException)
        {
            await DeleteImageQuietlyAsync(stored.StorageId, cancellationToken);
            throw;
        }

        await DeleteImageQuietlyAsync(promotion.Image?.StorageId, cancellationToken);
        return new PromotionImageResponse(url);
    }

    /// <summary><c>clublibertador/{env}/promotions/{promotionId}-{nonce}</c>: a new id per upload, so delivery URLs never change content.</summary>
    public string NewStorageId(string promotionId) => $"{storage.Folder}/promotions/{promotionId}-{Guid.NewGuid():N}";

    internal OwnPromotionResponse ToResponse(PromotionDocument promotion, DateTime now) => new(
        promotion.PublicId,
        promotion.Title,
        promotion.Description,
        promotion.Image is { } image ? storage.DeliveryUrl(image.StorageId, ImageRules.DetailWidth) : null,
        Utc(promotion.ExpiresAt),
        promotion.EffectiveStatus(now),
        promotion.ViewCount,
        Utc(promotion.CreatedAt),
        Utc(promotion.UpdatedAt),
        promotion.LastEditedByAdmin,
        promotion.RedemptionLimit);

    internal static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private Task RunOnBusinessAsync(
        string businessId, PromotionEditor editor, Func<IClientSessionHandle, Task<bool>> write, CancellationToken cancellationToken) =>
        RunAsync(
            async session =>
            {
                await TouchBusinessAsync(businessId, editor, session, cancellationToken);
                if (!await write(session))
                {
                    throw ConcurrentUpdate();
                }
            },
            ConcurrentUpdate,
            cancellationToken);

    /// <summary>The transaction; when concurrent writes to the business still conflict after the unit of work's retries, a 409.</summary>
    private async Task RunAsync(Func<IClientSessionHandle, Task> work, Func<ConflictException> onConflict, CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.RunAsync(work, cancellationToken);
        }
        catch (DependencyUnavailableException exception) when (exception.Code == MongoUnitOfWork.BusyCode)
        {
            throw onConflict();
        }
    }

    /// <summary>"Touch the parent": the owner needs it active (409 <c>business_suspended</c>), an admin only needs it to exist.</summary>
    private async Task<BusinessDocument> TouchBusinessAsync(
        string businessId, PromotionEditor editor, IClientSessionHandle session, CancellationToken cancellationToken) =>
        editor == PromotionEditor.Admin
            ? await businesses.TouchAsync(businessId, session, cancellationToken) ?? throw ConcurrentUpdate()
            : await businesses.TouchActiveAsync(businessId, session, cancellationToken) ?? throw Suspended();

    private async Task<(BusinessDocument Business, PromotionDocument Promotion)> FindCurrentAsync(string memberId, CancellationToken cancellationToken)
    {
        var business = await FindEditableBusinessAsync(memberId, cancellationToken);
        var promotion = await promotions.FindLatestAsync(business.PublicId, cancellationToken);
        return promotion is not null && promotion.IsCurrent(Now()) ? (business, promotion) : throw NotFound();
    }

    private async Task<BusinessDocument> FindEditableBusinessAsync(string memberId, CancellationToken cancellationToken)
    {
        var business = await FindBusinessAsync(memberId, cancellationToken);
        return business.Status == BusinessStatus.Suspended ? throw Suspended() : business;
    }

    private async Task<BusinessDocument> FindBusinessAsync(string memberId, CancellationToken cancellationToken) =>
        await businesses.FindByOwnerAsync(memberId, cancellationToken)
            ?? throw new NotFoundException(BusinessErrorCodes.NotFound, "The member has no business.");

    private async Task DeleteImageQuietlyAsync(string? storageId, CancellationToken cancellationToken)
    {
        if (storageId is null)
        {
            return;
        }

        try
        {
            await storage.DeleteAsync(storageId, cancellationToken);
        }
        catch (DependencyUnavailableException exception)
        {
            LogImageNotDeleted(logger, exception, storageId);
        }
    }

    private static PromotionDocument Apply(PromotionDocument promotion, PromotionRequest request)
    {
        promotion.Title = request.Title!.Trim();
        promotion.TitleKey = SearchKey.Normalize(promotion.Title);
        promotion.Description = request.Description!.Trim();
        promotion.ExpiresAt = StoredTime.Truncate(request.ExpiresAt!.Value.UtcDateTime);
        if (RedemptionLimits.TryParse(request.RedemptionLimit, out var limit))
        {
            promotion.RedemptionLimit = limit;
        }

        return promotion;
    }

    private DateTime Now() => StoredTime.UtcNow(timeProvider);

    private static ConflictException AlreadyActive() => new(PromotionErrorCodes.AlreadyActive, "The business already has an active promotion.");

    private static ConflictException ConcurrentUpdate() =>
        new(PromotionErrorCodes.ConcurrentUpdate, "The promotion changed meanwhile. Reload and try again.");

    private static NotFoundException NotFound() => new(PromotionErrorCodes.NotFound, "The business has no active promotion.");

    private static ConflictException Suspended() =>
        new(BusinessErrorCodes.Suspended, "The business is suspended; its promotion can't be changed.");

    private static BadRequestException InvalidImage(string description) => new(MediaErrorCodes.InvalidImage, description);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A replaced or rejected promotion image wasn't deleted; StorageId={StorageId}")]
    private static partial void LogImageNotDeleted(ILogger logger, Exception exception, string storageId);
}
