using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ClubLibertador.Api.Modules.Catalog.Features.Categories;

public sealed record CategoryResponse(string Id, string Name, int SortOrder);

/// <summary>Create or replace a category's name and position.</summary>
public sealed record CategoryRequest(string? Name, int? SortOrder);

internal static class CategoryErrorCodes
{
    public const string NotFound = "category_not_found";
    public const string NameTaken = "category_name_taken";
    public const string InUse = "category_in_use";
    public const string ConcurrentUpdate = "concurrent_update";
}

internal sealed class CategoryRequestValidator : AbstractValidator<CategoryRequest>
{
    public CategoryRequestValidator()
    {
        RuleFor(r => r.Name)
            .Must(name => name?.Trim().Length is >= CategoryDocument.NameMinLength and <= CategoryDocument.NameMaxLength)
            .WithMessage($"The name must have {CategoryDocument.NameMinLength} to {CategoryDocument.NameMaxLength} characters.");
        RuleFor(r => r.SortOrder).NotNull().InclusiveBetween(0, CategoryDocument.MaxSortOrder);
    }
}

/// <summary>
/// Category management; the name is unique ignoring case and accents, and a category used by a business can't be deleted. A rename also
/// rewrites the category name denormalized on promotions (spec 14), in the same transaction. Renames and deletes take the category's
/// exclusive lock (<see cref="ICategoryLocks"/>), so they conflict with a concurrent business or promotion write in the category instead of
/// leaving a stale name or a business without its category.
/// </summary>
internal sealed class CategoriesService(
    ICategoriesRepository categories,
    ICategoryLocks locks,
    IPromotionsRepository promotions,
    IMongoUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<CategoryResponse>> ListAsync(CancellationToken cancellationToken) =>
        [.. (await categories.ListAsync(cancellationToken)).Select(ToResponse)];

    public async Task<CategoryResponse> CreateAsync(CategoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = timeProvider.GetUtcNow();
        var id = Guid.CreateVersion7(now).ToString();
        var name = request.Name!.Trim();
        var category = new CategoryDocument
        {
            Code = id,
            PublicId = id,
            Name = name,
            NameKey = SearchKey.Normalize(name),
            SortOrder = request.SortOrder!.Value,
            CreatedAt = now.UtcDateTime,
            UpdatedAt = now.UtcDateTime,
        };

        if (await categories.InsertAsync(category, cancellationToken) == CategoryWriteResult.NameTaken)
        {
            throw NameTaken();
        }

        return ToResponse(category);
    }

    public async Task<CategoryResponse> UpdateAsync(string categoryId, CategoryRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var current = await FindAsync(categoryId, cancellationToken);
        var name = request.Name!.Trim();
        var sortOrder = request.SortOrder!.Value;
        await unitOfWork.RunAsync(
            async session =>
            {
                await locks.EnterExclusiveAsync(categoryId, session, cancellationToken);
                var result = await categories.UpdateAsync(
                    categoryId, current.Version, name, sortOrder, timeProvider.GetUtcNow().UtcDateTime, session, cancellationToken);
                if (result != CategoryWriteResult.Done)
                {
                    throw result == CategoryWriteResult.NameTaken ? NameTaken() : ConcurrentUpdate();
                }

                if (name != current.Name)
                {
                    await promotions.SetCategoryNameAsync(categoryId, name, session, cancellationToken);
                }
            },
            cancellationToken);
        return new CategoryResponse(categoryId, name, sortOrder);
    }

    public async Task DeleteAsync(string categoryId, CancellationToken cancellationToken)
    {
        var current = await FindAsync(categoryId, cancellationToken);
        await unitOfWork.RunAsync(
            async session =>
            {
                await locks.EnterExclusiveAsync(categoryId, session, cancellationToken);
                if (await categories.IsInUseAsync(categoryId, session, cancellationToken))
                {
                    throw new ConflictException(CategoryErrorCodes.InUse, "The category has businesses assigned.");
                }

                if (!await categories.DeleteAsync(categoryId, current.Version, session, cancellationToken))
                {
                    throw ConcurrentUpdate();
                }

                await locks.RemoveAsync(categoryId, session, cancellationToken);
            },
            cancellationToken);
    }

    private async Task<CategoryDocument> FindAsync(string categoryId, CancellationToken cancellationToken) =>
        await categories.FindAsync(categoryId, cancellationToken)
            ?? throw new NotFoundException(CategoryErrorCodes.NotFound, "Category not found.");

    private static CategoryResponse ToResponse(CategoryDocument category) => new(category.PublicId, category.Name, category.SortOrder);

    private static ConflictException NameTaken() => new(CategoryErrorCodes.NameTaken, "A category with this name already exists.");

    private static ConflictException ConcurrentUpdate() =>
        new(CategoryErrorCodes.ConcurrentUpdate, "The category changed meanwhile. Reload and try again.");
}

internal static class CategoriesEndpoints
{
    public const string Path = "/api/v1/categories";
    public const string AdminPath = "/api/v1/admin/categories";
    public const string CacheControl = "private, max-age=300";

    public static IEndpointRouteBuilder MapCategoriesEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(Path, ListAsync)
            .WithTags("Categories")
            .WithName("listCategories")
            .WithSummary("Lists the business categories in display order (cacheable by the browser for 5 minutes)")
            .RequireAuthorization(Policies.Member)
            .ProducesErrors(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status429TooManyRequests);

        var admin = app.MapGroup(AdminPath)
            .WithTags("Admin categories")
            .RequireAuthorization(Policies.Admin)
            .ProducesErrors(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status429TooManyRequests);

        admin.MapPost(string.Empty, CreateAsync)
            .WithName("createCategory")
            .WithSummary("Creates a category (name unique ignoring case and accents)")
            .Validate<CategoryRequest>()
            .ProducesErrors(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict);

        admin.MapPut("/{categoryId}", UpdateAsync)
            .WithName("updateCategory")
            .WithSummary("Renames or moves a category")
            .Validate<CategoryRequest>()
            .ProducesErrors(StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound, StatusCodes.Status409Conflict);

        admin.MapDelete("/{categoryId}", DeleteAsync)
            .WithName("deleteCategory")
            .WithSummary("Deletes a category no business uses")
            .ProducesErrors(StatusCodes.Status404NotFound, StatusCodes.Status409Conflict);

        return app;
    }

    private static async Task<Ok<ApiResponse<IReadOnlyList<CategoryResponse>>>> ListAsync(
        CategoriesService service, HttpResponse response, CancellationToken cancellationToken)
    {
        var categories = await service.ListAsync(cancellationToken);
        response.Headers.CacheControl = CacheControl;
        return TypedResults.Ok(ApiResponse.List(categories));
    }

    private static async Task<Created<ApiResponse<CategoryResponse>>> CreateAsync(
        CategoryRequest request, CategoriesService service, CancellationToken cancellationToken)
    {
        var category = await service.CreateAsync(request, cancellationToken);
        return TypedResults.Created($"{AdminPath}/{category.Id}", ApiResponse.Of(category));
    }

    private static async Task<Ok<ApiResponse<CategoryResponse>>> UpdateAsync(
        string categoryId, CategoryRequest request, CategoriesService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.UpdateAsync(categoryId, request, cancellationToken)));

    private static async Task<NoContent> DeleteAsync(string categoryId, CategoriesService service, CancellationToken cancellationToken)
    {
        await service.DeleteAsync(categoryId, cancellationToken);
        return TypedResults.NoContent();
    }
}

/// <summary>Seed: makes sure the defaults exist (they normally do since startup) and publishes their ids by code.</summary>
internal sealed class CategoriesSeedContributor(CategoryDefaultsSeeder defaults, ICategoriesRepository categories) : ISeedContributor
{
    public string Name => "categories";

    public int Order => SeedOrder.Categories;

    public int Version => 1;

    public async Task<int> SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var created = await defaults.EnsureAsync(cancellationToken);
        foreach (var category in await categories.ListAsync(cancellationToken))
        {
            context.Publish($"category:{category.Code}", category.PublicId);
        }

        return created;
    }
}
