using System.Text.RegularExpressions;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Modules.Catalog.Features.Categories;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using ClubLibertador.Api.Modules.Members.Public;
using FluentValidation;
using FluentValidation.Results;

namespace ClubLibertador.Api.Modules.Catalog.Features.Businesses;

/// <summary>The editable profile; status and visibility are never taken from the client.</summary>
public sealed record BusinessRequest(string? Name, string? CategoryId, string? Address, string? Phone, IDictionary<string, string>? Hours);

public sealed record BusinessResponse(
    string Id,
    string Name,
    string CategoryId,
    string CategoryName,
    string Address,
    string Phone,
    IReadOnlyDictionary<string, string> Hours,
    BusinessStatus Status,
    bool Visible,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

internal static class BusinessErrorCodes
{
    public const string NotFound = "business_not_found";
    public const string AlreadyRegistered = "business_already_registered";
    public const string Suspended = "business_suspended";
    public const string ConcurrentUpdate = "concurrent_update";
}

internal sealed partial class BusinessRequestValidator : AbstractValidator<BusinessRequest>
{
    public const int CategoryIdMaxLength = 64;

    public BusinessRequestValidator()
    {
        RuleFor(r => r.Name)
            .Must(name => name?.Trim().Length is >= BusinessDocument.NameMinLength and <= BusinessDocument.NameMaxLength)
            .WithMessage($"The name must have {BusinessDocument.NameMinLength} to {BusinessDocument.NameMaxLength} characters.");
        RuleFor(r => r.CategoryId).NotEmpty().MaximumLength(CategoryIdMaxLength);
        RuleFor(r => r.Address)
            .Must(address => address?.Trim().Length is > 0 and <= BusinessDocument.AddressMaxLength)
            .WithMessage($"The address must have 1 to {BusinessDocument.AddressMaxLength} characters.");
        RuleFor(r => r.Phone)
            .Must(phone => phone?.Trim() is { Length: > 0 and <= BusinessDocument.PhoneMaxLength } trimmed && PhonePattern().IsMatch(trimmed))
            .WithMessage($"The phone must have up to {BusinessDocument.PhoneMaxLength} digits, spaces, +, (, ) or -.");
        RuleForEach(r => r.Hours)
            .Must(day => BusinessDocument.Days.Contains(day.Key) && day.Value?.Trim().Length is > 0 and <= BusinessDocument.HoursMaxLength)
            .WithMessage($"Hours are keyed MONDAY to SUNDAY, each 1 to {BusinessDocument.HoursMaxLength} characters (leave a closed day out).")
            .When(r => r.Hours is not null);
    }

    [GeneratedRegex("^[0-9 +()-]+$")]
    private static partial Regex PhonePattern();
}

/// <summary>
/// The owner's business (spec 13): one per owner, registered with a BUSINESS or PREMIUM plan (policy), edited while not suspended. Every
/// write runs in a transaction that takes a shared stripe of the category's lock (<see cref="ICategoryLocks"/>), so it can't race a category
/// rename or delete while registrations in the same category don't serialize on one document; an edit also rewrites the business data
/// denormalized on its promotions (spec 14).
/// </summary>
internal sealed class BusinessesService(
    IBusinessesRepository businesses,
    ICategoriesRepository categories,
    ICategoryLocks categoryLocks,
    IPromotionsRepository promotions,
    IEntitlements entitlements,
    IMongoUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<BusinessResponse> RegisterAsync(string memberId, BusinessRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await businesses.FindByOwnerAsync(memberId, cancellationToken) is not null)
        {
            throw AlreadyRegistered();
        }

        var entitlement = await entitlements.GetAsync(memberId, cancellationToken);
        var now = StoredTime.UtcNow(timeProvider);
        var business = Apply(new BusinessDocument
        {
            PublicId = Guid.CreateVersion7(timeProvider.GetUtcNow()).ToString(),
            OwnerMemberId = memberId,
            Status = BusinessStatus.Active,
            OwnerBusinessPlanUntil = entitlement?.BusinessPlanUntil,
            CreatedAt = now,
            UpdatedAt = now,
        }, request);

        CategoryDocument? category = null;
        var inserted = false;
        await unitOfWork.RunAsync(
            async session =>
            {
                category = await LockCategoryAsync(business.CategoryId, session, cancellationToken);
                inserted = await businesses.TryInsertAsync(business, session, cancellationToken);
                if (!inserted)
                {
                    throw AlreadyRegistered();
                }
            },
            cancellationToken);

        return ToResponse(business, category!.Name, now);
    }

    public async Task<BusinessResponse> GetMineAsync(string memberId, CancellationToken cancellationToken)
    {
        var business = await FindMineAsync(memberId, cancellationToken);
        var category = await categories.FindAsync(business.CategoryId, cancellationToken);
        return ToResponse(business, category?.Name ?? string.Empty, timeProvider.GetUtcNow().UtcDateTime);
    }

    public async Task<BusinessResponse> UpdateMineAsync(string memberId, BusinessRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var current = await FindMineAsync(memberId, cancellationToken);
        if (current.Status == BusinessStatus.Suspended)
        {
            throw new ConflictException(BusinessErrorCodes.Suspended, "The business is suspended and can't be edited.");
        }

        var (updated, categoryName) = await UpdateProfileAsync(current, request, cancellationToken);
        return ToResponse(updated, categoryName, timeProvider.GetUtcNow().UtcDateTime);
    }

    /// <summary>
    /// Replaces the profile of <paramref name="current"/> if it is still at its version, locking the category and rewriting the business on its
    /// promotions; the owner's route refuses suspended businesses first, the admin's (spec 16) edits them too.
    /// </summary>
    internal async Task<(BusinessDocument Business, string CategoryName)> UpdateProfileAsync(
        BusinessDocument current, BusinessRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(request);
        var now = StoredTime.UtcNow(timeProvider);
        var expectedVersion = current.Version;
        var updated = Apply(current, request);
        updated.UpdatedAt = now;
        CategoryDocument? category = null;
        await unitOfWork.RunAsync(
            async session =>
            {
                category = await LockCategoryAsync(updated.CategoryId, session, cancellationToken);
                if (!await businesses.UpdateProfileAsync(updated.PublicId, expectedVersion, updated, now, session, cancellationToken))
                {
                    throw new ConflictException(BusinessErrorCodes.ConcurrentUpdate, "The business changed meanwhile. Reload and try again.");
                }

                await promotions.UpdateBusinessAsync(updated.PublicId, PromotionBusiness.From(updated, category.Name), session, cancellationToken);
            },
            cancellationToken);

        updated.Version = expectedVersion + 1;
        return (updated, category!.Name);
    }

    internal static BusinessResponse ToResponse(BusinessDocument business, string categoryName, DateTime now) => new(
        business.PublicId,
        business.Name,
        business.CategoryId,
        categoryName,
        business.Address,
        business.Phone,
        business.Hours,
        business.Status,
        business.IsVisible(now),
        Utc(business.CreatedAt),
        Utc(business.UpdatedAt));

    private async Task<BusinessDocument> FindMineAsync(string memberId, CancellationToken cancellationToken) =>
        await businesses.FindByOwnerAsync(memberId, cancellationToken)
            ?? throw new NotFoundException(BusinessErrorCodes.NotFound, "The member has no business.");

    private async Task<CategoryDocument> LockCategoryAsync(
        string categoryId, MongoDB.Driver.IClientSessionHandle session, CancellationToken cancellationToken)
    {
        var category = await categories.FindAsync(categoryId, session, cancellationToken)
            ?? throw new ValidationException([new ValidationFailure(nameof(BusinessRequest.CategoryId), "The category doesn't exist.")]);
        await categoryLocks.EnterSharedAsync(categoryId, session, cancellationToken);
        return category;
    }

    private static BusinessDocument Apply(BusinessDocument business, BusinessRequest request)
    {
        var name = request.Name!.Trim();
        business.Name = name;
        business.NameKey = SearchKey.Normalize(name);
        business.CategoryId = request.CategoryId!;
        business.Address = request.Address!.Trim();
        business.Phone = request.Phone!.Trim();
        business.Hours = BusinessDocument.Days
            .Where(day => request.Hours?.ContainsKey(day) == true)
            .ToDictionary(day => day, day => request.Hours![day].Trim(), StringComparer.Ordinal);
        return business;
    }

    private static ConflictException AlreadyRegistered() =>
        new(BusinessErrorCodes.AlreadyRegistered, "The member already registered a business.");

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
