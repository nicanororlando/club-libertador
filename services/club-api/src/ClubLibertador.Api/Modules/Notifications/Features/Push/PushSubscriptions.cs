using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Notifications.Features.Push;

internal static class NotificationsCollections
{
    public const string PushSubscriptions = "pushSubscriptions";
    public const string NotificationLog = "notificationLog";
}

/// <summary>A browser's Web Push subscription (spec 20), owned by the member who registered the endpoint last.</summary>
internal sealed class PushSubscriptionDocument
{
    public const int EndpointMaxLength = 1000;
    public const int UserAgentMaxLength = 200;

    /// <summary>Consecutive failed sends after which the subscription is deleted.</summary>
    public const int MaxFailures = 5;

    public ObjectId Id { get; set; }

    public string PublicId { get; set; } = string.Empty;

    public string MemberId { get; set; } = string.Empty;

    public string Endpoint { get; set; } = string.Empty;

    public string P256dh { get; set; } = string.Empty;

    public string Auth { get; set; } = string.Empty;

    public string? UserAgent { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>The last subscribe or successful send; idle subscriptions (180 days) are deleted by the retention job (spec 22).</summary>
    public DateTime ActiveAt { get; set; }

    public DateTime? LastSuccessAt { get; set; }

    public int Failures { get; set; }
}

internal sealed class NotificationsIndexes : IIndexDefinitions
{
    /// <summary>How long the notification log keeps a sent notification (spec 20; Ley 25.326 retention, spec 22).</summary>
    public static readonly TimeSpan NotificationLogLifetime = TimeSpan.FromDays(30);

    public async Task EnsureAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var keys = Builders<BsonDocument>.IndexKeys;

        await database.GetCollection<BsonDocument>(NotificationsCollections.PushSubscriptions).Indexes.CreateManyAsync(
            [
                new(keys.Ascending("endpoint"), new CreateIndexOptions { Name = "endpoint_unique", Unique = true }),
                new(keys.Ascending("memberId").Descending("activeAt"), new CreateIndexOptions { Name = "memberId_activeAt" }),
                new(keys.Ascending("activeAt"), new CreateIndexOptions { Name = "activeAt" }),
            ],
            cancellationToken);

        await database.GetCollection<BsonDocument>(NotificationsCollections.NotificationLog).Indexes.CreateManyAsync(
            [
                new(keys.Ascending("memberId").Ascending("day"), new CreateIndexOptions { Name = "memberId_day_unique", Unique = true }),
                new(keys.Ascending("sentAt"), new CreateIndexOptions { Name = "sentAt_ttl", ExpireAfter = NotificationLogLifetime }),
            ],
            cancellationToken);
    }
}

internal interface IPushSubscriptionsRepository
{
    /// <summary>Creates the subscription or reassigns its endpoint to <paramref name="subscription"/>'s member with the new keys.</summary>
    Task<PushSubscriptionDocument> UpsertAsync(PushSubscriptionDocument subscription, CancellationToken cancellationToken);

    /// <summary>Deletes the member's oldest subscriptions beyond <paramref name="keep"/>; returns how many.</summary>
    Task<long> TrimAsync(string memberId, int keep, CancellationToken cancellationToken);

    /// <summary>Deletes the member's subscription with <paramref name="endpoint"/>; <c>false</c> when the member has none with it.</summary>
    Task<bool> DeleteAsync(string memberId, string endpoint, CancellationToken cancellationToken);

    /// <summary>The member's subscriptions, newest first (at most <see cref="PushSubscriptionsService.MaxPerMember"/>).</summary>
    Task<IReadOnlyList<PushSubscriptionDocument>> ListAsync(string memberId, CancellationToken cancellationToken);

    Task MarkDeliveredAsync(string publicId, DateTime now, CancellationToken cancellationToken);

    /// <summary>Counts a failed send; deletes the subscription at <see cref="PushSubscriptionDocument.MaxFailures"/>. True when deleted.</summary>
    Task<bool> MarkFailedAsync(string publicId, CancellationToken cancellationToken);

    Task DeleteByIdAsync(string publicId, CancellationToken cancellationToken);

    Task<long> DeleteAllAsync(string memberId, CancellationToken cancellationToken);
}

internal sealed class PushSubscriptionsRepository(IMongoDatabase database) : IPushSubscriptionsRepository
{
    private static readonly UpdateDefinitionBuilder<PushSubscriptionDocument> Update = Builders<PushSubscriptionDocument>.Update;

    private readonly IMongoCollection<PushSubscriptionDocument> _subscriptions =
        database.GetCollection<PushSubscriptionDocument>(NotificationsCollections.PushSubscriptions);

    public async Task<PushSubscriptionDocument> UpsertAsync(PushSubscriptionDocument subscription, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        var update = Update
            .Set(s => s.MemberId, subscription.MemberId)
            .Set(s => s.P256dh, subscription.P256dh)
            .Set(s => s.Auth, subscription.Auth)
            .Set(s => s.UserAgent, subscription.UserAgent)
            .Set(s => s.ActiveAt, subscription.ActiveAt)
            .Set(s => s.Failures, 0)
            .SetOnInsert(s => s.PublicId, subscription.PublicId)
            .SetOnInsert(s => s.CreatedAt, subscription.CreatedAt);
        var options = new FindOneAndUpdateOptions<PushSubscriptionDocument> { IsUpsert = true, ReturnDocument = ReturnDocument.After };
        try
        {
            return await _subscriptions.FindOneAndUpdateAsync(s => s.Endpoint == subscription.Endpoint, update, options, cancellationToken);
        }
        catch (MongoCommandException exception) when (exception.Code == 11000)
        {
            // Two first subscribes of one endpoint at once: the other insert won; this one updates it.
            return await _subscriptions.FindOneAndUpdateAsync(s => s.Endpoint == subscription.Endpoint, update, options, cancellationToken);
        }
    }

    public async Task<long> TrimAsync(string memberId, int keep, CancellationToken cancellationToken)
    {
        var stale = await _subscriptions.Find(s => s.MemberId == memberId)
            .SortByDescending(s => s.ActiveAt)
            .Skip(keep)
            .Limit(PushSubscriptionsService.MaxPerMember)
            .Project(s => s.Id)
            .ToListAsync(cancellationToken);
        if (stale.Count == 0)
        {
            return 0;
        }

        return (await _subscriptions.DeleteManyAsync(s => stale.Contains(s.Id), cancellationToken)).DeletedCount;
    }

    public async Task<bool> DeleteAsync(string memberId, string endpoint, CancellationToken cancellationToken) =>
        (await _subscriptions.DeleteOneAsync(s => s.Endpoint == endpoint && s.MemberId == memberId, cancellationToken)).DeletedCount > 0;

    public async Task<IReadOnlyList<PushSubscriptionDocument>> ListAsync(string memberId, CancellationToken cancellationToken) =>
        await _subscriptions.Find(s => s.MemberId == memberId)
            .SortByDescending(s => s.ActiveAt)
            .Limit(PushSubscriptionsService.MaxPerMember)
            .ToListAsync(cancellationToken);

    public Task MarkDeliveredAsync(string publicId, DateTime now, CancellationToken cancellationToken) =>
        _subscriptions.UpdateOneAsync(
            s => s.PublicId == publicId,
            Update.Set(s => s.LastSuccessAt, now).Set(s => s.ActiveAt, now).Set(s => s.Failures, 0),
            cancellationToken: cancellationToken);

    public async Task<bool> MarkFailedAsync(string publicId, CancellationToken cancellationToken)
    {
        var updated = await _subscriptions.FindOneAndUpdateAsync(
            s => s.PublicId == publicId,
            Update.Inc(s => s.Failures, 1),
            new FindOneAndUpdateOptions<PushSubscriptionDocument> { ReturnDocument = ReturnDocument.After },
            cancellationToken);
        if (updated is null || updated.Failures < PushSubscriptionDocument.MaxFailures)
        {
            return false;
        }

        await DeleteByIdAsync(publicId, cancellationToken);
        return true;
    }

    public Task DeleteByIdAsync(string publicId, CancellationToken cancellationToken) =>
        _subscriptions.DeleteOneAsync(s => s.PublicId == publicId, cancellationToken);

    public async Task<long> DeleteAllAsync(string memberId, CancellationToken cancellationToken) =>
        (await _subscriptions.DeleteManyAsync(s => s.MemberId == memberId, cancellationToken)).DeletedCount;
}

public sealed record PushSubscriptionKeys(string? P256dh, string? Auth);

/// <summary>The browser's <c>PushSubscription.toJSON()</c> (its <c>expirationTime</c> is ignored).</summary>
public sealed record PushSubscriptionRequest(string? Endpoint, PushSubscriptionKeys? Keys);

public sealed record PushUnsubscribeRequest(string? Endpoint);

/// <summary>A stored subscription: only its push service host is returned.</summary>
public sealed record PushSubscriptionResponse(string Id, string PushService, DateTimeOffset CreatedAt);

public sealed record PushPublicKeyResponse(string PublicKey);

internal static class NotificationsErrorCodes
{
    public const string SubscriptionNotFound = "push_subscription_not_found";
    public const string PushUnavailable = "push_unavailable";
}

internal sealed class PushSubscriptionRequestValidator : AbstractValidator<PushSubscriptionRequest>
{
    public PushSubscriptionRequestValidator()
    {
        RuleFor(r => r.Endpoint)
            .NotEmpty()
            .MaximumLength(PushSubscriptionDocument.EndpointMaxLength)
            .Must(PushServices.IsAllowed)
            .WithMessage("The endpoint must be an https URL of a known push service.");
        RuleFor(r => r.Keys).NotNull();
        RuleFor(r => r.Keys!.P256dh)
            .Must(WebPushKeys.IsValidPublicKey)
            .WithMessage("keys.p256dh must be a base64url P-256 public key.")
            .When(r => r.Keys is not null);
        RuleFor(r => r.Keys!.Auth)
            .Must(WebPushKeys.IsValidAuthSecret)
            .WithMessage("keys.auth must be a base64url 16-byte secret.")
            .When(r => r.Keys is not null);
    }
}

internal sealed class PushUnsubscribeRequestValidator : AbstractValidator<PushUnsubscribeRequest>
{
    public PushUnsubscribeRequestValidator() =>
        RuleFor(r => r.Endpoint).NotEmpty().MaximumLength(PushSubscriptionDocument.EndpointMaxLength);
}

/// <summary>
/// Push subscriptions (spec 20): an endpoint belongs to whoever registered it last (upsert by endpoint reassigns it to the caller, never
/// lists anyone else's), a member keeps at most <see cref="MaxPerMember"/> (the least recently active are dropped), and only the owner can
/// delete theirs (404 otherwise).
/// </summary>
internal sealed class PushSubscriptionsService(
    IPushSubscriptionsRepository subscriptions,
    VapidKeyProvider keys,
    IValidator<PushUnsubscribeRequest> unsubscribeValidator,
    TimeProvider timeProvider)
{
    public const int MaxPerMember = 10;

    public PushPublicKeyResponse GetPublicKey() =>
        keys.Keys is { } pair
            ? new PushPublicKeyResponse(pair.PublicKey)
            : throw new DependencyUnavailableException(NotificationsErrorCodes.PushUnavailable, "Push notifications aren't available yet.");

    public async Task<PushSubscriptionResponse> SubscribeAsync(
        string memberId, PushSubscriptionRequest request, string? userAgent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = GetPublicKey();
        var now = StoredTime.UtcNow(timeProvider);
        var stored = await subscriptions.UpsertAsync(
            new PushSubscriptionDocument
            {
                PublicId = Guid.CreateVersion7(timeProvider.GetUtcNow()).ToString(),
                MemberId = memberId,
                Endpoint = request.Endpoint!,
                P256dh = request.Keys!.P256dh!,
                Auth = request.Keys.Auth!,
                UserAgent = UserAgent(userAgent),
                CreatedAt = now,
                ActiveAt = now,
            },
            cancellationToken);
        await subscriptions.TrimAsync(memberId, MaxPerMember, cancellationToken);
        return new PushSubscriptionResponse(
            stored.PublicId, new Uri(stored.Endpoint).Host, new DateTimeOffset(DateTime.SpecifyKind(stored.CreatedAt, DateTimeKind.Utc)));
    }

    private static string? UserAgent(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Length > PushSubscriptionDocument.UserAgentMaxLength ? value[..PushSubscriptionDocument.UserAgentMaxLength] : value;

    public async Task UnsubscribeAsync(string memberId, PushUnsubscribeRequest? request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw new ValidationException("The request body is required.");
        }

        var validation = await unsubscribeValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
        {
            throw new ValidationException(validation.Errors);
        }

        if (!await subscriptions.DeleteAsync(memberId, request.Endpoint!, cancellationToken))
        {
            throw new NotFoundException(NotificationsErrorCodes.SubscriptionNotFound, "The member has no such push subscription.");
        }
    }
}

internal static class PushEndpoints
{
    public const string PublicKeyPath = "/api/v1/push/public-key";
    public const string SubscriptionsPath = "/api/v1/users/me/push-subscriptions";

    public static IEndpointRouteBuilder MapPushEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(PublicKeyPath, GetPublicKey)
            .WithTags("Notifications")
            .WithName("getPushPublicKey")
            .WithSummary("Returns the VAPID public key browsers subscribe with; 503 while push isn't configured")
            .AllowAnonymous()
            .RequireRateLimit(RateLimitPolicies.Default)
            .ProducesErrors(StatusCodes.Status429TooManyRequests, StatusCodes.Status503ServiceUnavailable);

        var group = app.MapGroup(SubscriptionsPath)
            .WithTags("Notifications")
            .RequireAuthorization(Policies.Member)
            .ProducesErrors(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status429TooManyRequests);

        group.MapPost(string.Empty, SubscribeAsync)
            .WithName("subscribeToPush")
            .WithSummary("Registers this browser's push subscription for the member (upsert by endpoint; 10 per hour)")
            .RequireRateLimit(RateLimitPolicies.PushSubscriptions)
            .Validate<PushSubscriptionRequest>()
            .ProducesErrors(StatusCodes.Status400BadRequest, StatusCodes.Status503ServiceUnavailable);

        group.MapDelete(string.Empty, UnsubscribeAsync)
            .WithName("unsubscribeFromPush")
            .WithSummary("Deletes the member's push subscription with the given endpoint")
            .WithOptionalJsonBody<PushUnsubscribeRequest>()
            .ProducesErrors(StatusCodes.Status400BadRequest, StatusCodes.Status404NotFound);

        return app;
    }

    private static Ok<ApiResponse<PushPublicKeyResponse>> GetPublicKey(PushSubscriptionsService service) =>
        TypedResults.Ok(ApiResponse.Of(service.GetPublicKey()));

    private static async Task<Created<ApiResponse<PushSubscriptionResponse>>> SubscribeAsync(
        PushSubscriptionRequest request, HttpRequest http, ICurrentUser user, PushSubscriptionsService service, CancellationToken cancellationToken)
    {
        var subscription = await service.SubscribeAsync(user.MemberId!, request, http.Headers.UserAgent.ToString(), cancellationToken);
        return TypedResults.Created((string?)null, ApiResponse.Of(subscription));
    }

    private static async Task<NoContent> UnsubscribeAsync(
        HttpRequest request, ICurrentUser user, PushSubscriptionsService service, CancellationToken cancellationToken)
    {
        var body = await OptionalJsonBody.ReadAsync<PushUnsubscribeRequest>(request, cancellationToken);
        await service.UnsubscribeAsync(user.MemberId!, body, cancellationToken);
        return TypedResults.NoContent();
    }
}
