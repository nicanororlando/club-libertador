using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Members.Features.Preferences;

public enum ThemePreference
{
    System,
    Light,
    Dark,
}

public enum TextSizePreference
{
    Normal,
    Large,
}

/// <summary>The member's preferences (spec 20); also the <c>PUT</c> body, which replaces all of them.</summary>
public sealed record PreferencesResponse(
    ThemePreference Theme, TextSizePreference TextSize, IReadOnlyList<string> FavoriteCategoryIds, bool NotifyNewPromotions);

/// <summary>Every field is required (<c>PUT</c> replaces the preferences); favorites in the member's order.</summary>
public sealed record PreferencesRequest(
    ThemePreference? Theme, TextSizePreference? TextSize, IReadOnlyList<string>? FavoriteCategoryIds, bool? NotifyNewPromotions);

/// <summary>Stored on the member (<c>members.preferences</c>); a member without it has the defaults.</summary>
internal sealed class MemberPreferences
{
    public const int MaxFavorites = 10;
    public const int CategoryIdMaxLength = 64;

    [BsonSerializer(typeof(UpperSnakeEnumSerializer<ThemePreference>))]
    public ThemePreference Theme { get; set; }

    [BsonSerializer(typeof(UpperSnakeEnumSerializer<TextSizePreference>))]
    public TextSizePreference TextSize { get; set; }

    public List<string> FavoriteCategoryIds { get; set; } = [];

    public bool NotifyNewPromotions { get; set; }
}

internal sealed class PreferencesRequestValidator : AbstractValidator<PreferencesRequest>
{
    public PreferencesRequestValidator()
    {
        RuleFor(r => r.Theme).NotNull().IsInEnum();
        RuleFor(r => r.TextSize).NotNull().IsInEnum();
        RuleFor(r => r.NotifyNewPromotions).NotNull();
        RuleFor(r => r.FavoriteCategoryIds)
            .Cascade(CascadeMode.Stop)
            .NotNull()
            .Must(ids => ids!.Count <= MemberPreferences.MaxFavorites)
            .WithMessage($"Choose at most {MemberPreferences.MaxFavorites} favorite categories.")
            .Must(ids => ids!.Distinct(StringComparer.Ordinal).Count() == ids!.Count)
            .WithMessage("Favorite categories can't repeat.");
        RuleForEach(r => r.FavoriteCategoryIds).NotEmpty().MaximumLength(MemberPreferences.CategoryIdMaxLength);
    }
}

internal interface IPreferencesRepository
{
    /// <summary>The member's stored preferences, or <c>null</c> when they never saved any (or there is no such member).</summary>
    Task<MemberPreferences?> FindAsync(string memberId, CancellationToken cancellationToken);

    /// <summary>Replaces the preferences; <c>false</c> when there is no such member.</summary>
    Task<bool> SetAsync(string memberId, MemberPreferences preferences, DateTime now, CancellationToken cancellationToken);
}

/// <summary>The preferences part of <c>members</c> (last write wins: the member edits only their own, from one screen).</summary>
internal sealed class PreferencesRepository(IMongoDatabase database) : IPreferencesRepository
{
    private readonly IMongoCollection<MemberDocument> _members = database.GetCollection<MemberDocument>(MembersCollections.Members);

    public async Task<MemberPreferences?> FindAsync(string memberId, CancellationToken cancellationToken) =>
        await _members.Find(m => m.PublicId == memberId)
            .Project(m => m.Preferences)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<bool> SetAsync(string memberId, MemberPreferences preferences, DateTime now, CancellationToken cancellationToken)
    {
        var result = await _members.UpdateOneAsync(
            m => m.PublicId == memberId,
            Builders<MemberDocument>.Update.Set(m => m.Preferences, preferences).Set(m => m.UpdatedAt, now),
            cancellationToken: cancellationToken);
        return result.MatchedCount > 0;
    }
}

internal sealed class PreferencesService(IPreferencesRepository preferences, TimeProvider timeProvider)
{
    public static PreferencesResponse Defaults { get; } = new(ThemePreference.System, TextSizePreference.Normal, [], false);

    public async Task<PreferencesResponse> GetAsync(string memberId, CancellationToken cancellationToken) =>
        await preferences.FindAsync(memberId, cancellationToken) is { } stored ? ToResponse(stored) : Defaults;

    public async Task<PreferencesResponse> SetAsync(string memberId, PreferencesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var stored = new MemberPreferences
        {
            Theme = request.Theme!.Value,
            TextSize = request.TextSize!.Value,
            FavoriteCategoryIds = [.. request.FavoriteCategoryIds!],
            NotifyNewPromotions = request.NotifyNewPromotions!.Value,
        };
        if (!await preferences.SetAsync(memberId, stored, timeProvider.GetUtcNow().UtcDateTime, cancellationToken))
        {
            throw new NotFoundException(MembersErrorCodes.MemberNotFound, "Member not found.");
        }

        return ToResponse(stored);
    }

    internal static PreferencesResponse ToResponse(MemberPreferences stored) =>
        new(stored.Theme, stored.TextSize, stored.FavoriteCategoryIds, stored.NotifyNewPromotions);
}

/// <summary>
/// <see cref="IMemberAudience"/> over <c>members</c>, on the index
/// <c>{ preferences.favoriteCategoryIds: 1, preferences.notifyNewPromotions: 1, publicId: 1 }</c>; the entitlement rule is applied as a
/// filter on the fetched documents (<see cref="EntitlementRule.PaidFilter"/>, <see cref="EntitlementRule.ComplimentaryFilter"/>).
/// </summary>
internal sealed class MemberAudience(IMongoDatabase database, TimeProvider timeProvider) : IMemberAudience
{
    private static readonly FilterDefinitionBuilder<MemberDocument> Filter = Builders<MemberDocument>.Filter;

    private readonly IMongoCollection<MemberDocument> _members = database.GetCollection<MemberDocument>(MembersCollections.Members);

    public async Task<IReadOnlyList<string>> FindNotifiableAsync(
        string categoryId, string? afterMemberId, int batchSize, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(batchSize, IMemberAudience.MaxBatch);
        var now = timeProvider.GetUtcNow();
        var filter = Filter.AnyEq(m => m.Preferences!.FavoriteCategoryIds, categoryId)
            & Filter.Eq(m => m.Preferences!.NotifyNewPromotions, true)
            & Filter.Eq(m => m.DeletionRequestedAt, null)
            & (EntitlementRule.PaidFilter(now) | EntitlementRule.ComplimentaryFilter(now));
        if (afterMemberId is not null)
        {
            filter &= Filter.Gt(m => m.PublicId, afterMemberId);
        }

        return await _members.Find(filter)
            .SortBy(m => m.PublicId)
            .Limit(batchSize)
            .Project(m => m.PublicId)
            .ToListAsync(cancellationToken);
    }
}

internal static class PreferencesEndpoints
{
    public const string Path = "/api/v1/users/me/preferences";

    public static IEndpointRouteBuilder MapPreferencesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(Path)
            .WithTags("Members")
            .RequireAuthorization(Policies.Member)
            .ProducesErrors(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status429TooManyRequests);

        group.MapGet(string.Empty, GetAsync)
            .WithName("getMyPreferences")
            .WithSummary("Returns the member's theme, text size, favorite categories and notification flag (defaults until saved)");

        group.MapPut(string.Empty, PutAsync)
            .WithName("updateMyPreferences")
            .WithSummary("Replaces the member's preferences (at most 10 favorite categories, in the member's order)")
            .Validate<PreferencesRequest>()
            .ProducesErrors(StatusCodes.Status400BadRequest);

        return app;
    }

    private static async Task<Ok<ApiResponse<PreferencesResponse>>> GetAsync(
        ICurrentUser user, PreferencesService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.GetAsync(user.MemberId!, cancellationToken)));

    private static async Task<Ok<ApiResponse<PreferencesResponse>>> PutAsync(
        PreferencesRequest request, ICurrentUser user, PreferencesService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.SetAsync(user.MemberId!, request, cancellationToken)));
}
