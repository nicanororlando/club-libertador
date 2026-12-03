using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Modules.Billing.Features.Subscriptions;
using ClubLibertador.Api.Modules.Billing.Features.Webhooks;
using ClubLibertador.Api.Modules.Members.Public;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Billing.Features.MercadoPago;

internal static class FakeMercadoPagoCollections
{
    public const string Preapprovals = "devMercadoPagoPreapprovals";
    public const string Payments = "devMercadoPagoPayments";
}

/// <summary>A preapproval of the local fake Mercado Pago (DEC-010); <c>_id</c> is the preapproval id.</summary>
internal sealed class FakePreapprovalDocument
{
    [BsonId]
    public string Id { get; set; } = string.Empty;

    public string ExternalReference { get; set; } = string.Empty;

    public string PayerEmail { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;

    public int AmountArs { get; set; }

    public DateTime StartDate { get; set; }

    public PreapprovalStatus Status { get; set; }

    public string BackUrl { get; set; } = string.Empty;

    public string InitPoint { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}

/// <summary>A charge of the local fake Mercado Pago; <c>_id</c> is the authorized payment id.</summary>
internal sealed class FakeAuthorizedPaymentDocument
{
    [BsonId]
    public string Id { get; set; } = string.Empty;

    public string PreapprovalId { get; set; } = string.Empty;

    public int AmountArs { get; set; }

    public AuthorizedPaymentStatus Status { get; set; }

    public DateTime Date { get; set; }
}

internal sealed class FakeMercadoPagoIndexes : IIndexDefinitions
{
    public async Task EnsureAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var keys = Builders<BsonDocument>.IndexKeys;
        await database.GetCollection<BsonDocument>(FakeMercadoPagoCollections.Preapprovals).Indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(
                keys.Ascending("externalReference"), new CreateIndexOptions { Name = "externalReference_unique", Unique = true }),
            cancellationToken: cancellationToken);
        await database.GetCollection<BsonDocument>(FakeMercadoPagoCollections.Payments).Indexes.CreateOneAsync(
            new CreateIndexModel<BsonDocument>(keys.Ascending("preapprovalId"), new CreateIndexOptions { Name = "preapprovalId" }),
            cancellationToken: cancellationToken);
    }
}

/// <summary>
/// The local Mercado Pago (<c>MercadoPago:Mode = Fake</c>, Development only; DEC-010): preapprovals live in <c>devMercadoPagoPreapprovals</c>
/// and checkout opens <c>{APP_PUBLIC_URL}/dev/checkout/{id}</c>, where the member confirms with a test card. Pause, resume and cancel
/// only update the record.
/// </summary>
internal sealed class FakeMercadoPagoGateway(IMongoDatabase database, IOptions<AppOptions> app, TimeProvider timeProvider) : IMercadoPagoGateway
{
    public const string CheckoutPath = "/dev/checkout/";

    private readonly IMongoCollection<FakePreapprovalDocument> _preapprovals =
        database.GetCollection<FakePreapprovalDocument>(FakeMercadoPagoCollections.Preapprovals);

    private readonly IMongoCollection<FakeAuthorizedPaymentDocument> _payments =
        database.GetCollection<FakeAuthorizedPaymentDocument>(FakeMercadoPagoCollections.Payments);

    public async Task<Preapproval> CreatePreapprovalAsync(PreapprovalRequest request, string idempotencyKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await FindDocumentAsync(request.ExternalReference, cancellationToken) is { } existing)
        {
            return ToPreapproval(existing);
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var id = $"dev-{Guid.NewGuid():N}";
        var preapproval = new FakePreapprovalDocument
        {
            Id = id,
            ExternalReference = request.ExternalReference,
            PayerEmail = request.PayerEmail,
            Reason = request.Reason,
            AmountArs = request.AmountArs,
            StartDate = request.StartDate.UtcDateTime,
            Status = PreapprovalStatus.Pending,
            BackUrl = request.BackUrl,
            InitPoint = $"{app.Value.Origin}{CheckoutPath}{id}",
            CreatedAt = now,
            UpdatedAt = now,
        };
        await _preapprovals.InsertOneAsync(preapproval, cancellationToken: cancellationToken);
        return ToPreapproval(preapproval);
    }

    public async Task<Preapproval?> GetPreapprovalAsync(string preapprovalId, CancellationToken cancellationToken) =>
        await GetDocumentAsync(preapprovalId, cancellationToken) is { } found ? ToPreapproval(found) : null;

    public async Task<Preapproval?> FindPreapprovalAsync(string externalReference, CancellationToken cancellationToken) =>
        await FindDocumentAsync(externalReference, cancellationToken) is { } found ? ToPreapproval(found) : null;

    public async Task UpdatePreapprovalStatusAsync(string preapprovalId, PreapprovalStatus status, CancellationToken cancellationToken)
    {
        var result = await _preapprovals.UpdateOneAsync(
            p => p.Id == preapprovalId,
            Builders<FakePreapprovalDocument>.Update.Set(p => p.Status, status).Set(p => p.UpdatedAt, timeProvider.GetUtcNow().UtcDateTime),
            cancellationToken: cancellationToken);
        if (result.MatchedCount == 0)
        {
            throw MercadoPagoRegistration.Unavailable();
        }
    }

    public async Task<AuthorizedPayment?> GetAuthorizedPaymentAsync(string authorizedPaymentId, CancellationToken cancellationToken)
    {
        var found = await _payments.Find(p => p.Id == authorizedPaymentId).FirstOrDefaultAsync(cancellationToken);
        return found is null
            ? null
            : new AuthorizedPayment(found.Id, found.PreapprovalId, found.AmountArs, found.Status, new DateTimeOffset(DateTime.SpecifyKind(found.Date, DateTimeKind.Utc)));
    }

    public Task<FakePreapprovalDocument?> GetDocumentAsync(string preapprovalId, CancellationToken cancellationToken) =>
        _preapprovals.Find(p => p.Id == preapprovalId).FirstOrDefaultAsync(cancellationToken)!;

    /// <summary>
    /// The test card was accepted: <c>authorized</c>, plus an approved first charge when the subscription starts charging now (no free months);
    /// returns that charge's id.
    /// </summary>
    public async Task<string?> AuthorizeAsync(FakePreapprovalDocument preapproval, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(preapproval);
        await UpdatePreapprovalStatusAsync(preapproval.Id, PreapprovalStatus.Authorized, cancellationToken);
        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (preapproval.StartDate > now)
        {
            return null;
        }

        var payment = new FakeAuthorizedPaymentDocument
        {
            Id = $"dev-pay-{Guid.NewGuid():N}",
            PreapprovalId = preapproval.Id,
            AmountArs = preapproval.AmountArs,
            Status = AuthorizedPaymentStatus.Approved,
            Date = now,
        };
        await _payments.InsertOneAsync(payment, cancellationToken: cancellationToken);
        return payment.Id;
    }

    private Task<FakePreapprovalDocument?> FindDocumentAsync(string externalReference, CancellationToken cancellationToken) =>
        _preapprovals.Find(p => p.ExternalReference == externalReference).FirstOrDefaultAsync(cancellationToken)!;

    private static Preapproval ToPreapproval(FakePreapprovalDocument p) => new(
        p.Id,
        p.ExternalReference,
        p.Status,
        p.InitPoint,
        p.AmountArs,
        new DateTimeOffset(DateTime.SpecifyKind(p.StartDate, DateTimeKind.Utc)),
        null);
}

/// <summary>The local checkout page's data: the plan and amount the member is about to pay with the test card.</summary>
public sealed record DevPreapprovalResponse(
    string Id, string CheckoutId, PlanCode Plan, string PlanName, int AmountArs, bool Trial, DateTimeOffset StartDate, string Status, string BackUrl);

public sealed record DevCheckoutResult(string BackUrl);

/// <summary>
/// <c>/api/dev/mercado-pago/preapprovals/{id}</c>: the local checkout's routes (mapped only in Fake mode, excluded from the OpenAPI contract).
/// Only the member who started the checkout reaches it (404 otherwise). Authorize and reject go through <see cref="WebhookIntake"/>, the
/// same processing as a verified webhook.
/// </summary>
internal static class DevMercadoPagoEndpoints
{
    public const string Prefix = "/api/dev/mercado-pago/preapprovals";

    public static IEndpointRouteBuilder MapDevMercadoPagoEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(Prefix)
            .WithTags("Local Mercado Pago")
            .ExcludeFromDescription()
            .RequireAuthorization(Policies.Member);

        group.MapGet("/{preapprovalId}", GetAsync).WithName("devGetPreapproval");
        group.MapPost("/{preapprovalId}/authorize", AuthorizeAsync).WithName("devAuthorizePreapproval");
        group.MapPost("/{preapprovalId}/reject", RejectAsync).WithName("devRejectPreapproval");
        return app;
    }

    private static async Task<Ok<ApiResponse<DevPreapprovalResponse>>> GetAsync(
        string preapprovalId,
        ICurrentUser user,
        FakeMercadoPagoGateway fake,
        IBillingSubscriptionsRepository subscriptions,
        IPlanCatalog plans,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var (preapproval, checkout) = await FindOwnAsync(preapprovalId, user, fake, subscriptions, cancellationToken);
        var plan = await plans.GetAsync(checkout.Plan, cancellationToken);
        return TypedResults.Ok(ApiResponse.Of(new DevPreapprovalResponse(
            preapproval.Id,
            checkout.PublicId,
            checkout.Plan,
            plan?.DisplayName ?? UpperSnakeNames.Of(checkout.Plan),
            preapproval.AmountArs,
            preapproval.StartDate > timeProvider.GetUtcNow().UtcDateTime,
            BillingMapper.Utc(preapproval.StartDate),
            MercadoPagoClient.StatusName(preapproval.Status),
            preapproval.BackUrl)));
    }

    private static async Task<Ok<ApiResponse<DevCheckoutResult>>> AuthorizeAsync(
        string preapprovalId,
        ICurrentUser user,
        FakeMercadoPagoGateway fake,
        IBillingSubscriptionsRepository subscriptions,
        WebhookIntake intake,
        CancellationToken cancellationToken)
    {
        var (preapproval, _) = await FindOwnPendingAsync(preapprovalId, user, fake, subscriptions, cancellationToken);
        var paymentId = await fake.AuthorizeAsync(preapproval, cancellationToken);
        await NotifyAsync(intake, MercadoPagoNotificationHandler.PreapprovalType, preapproval.Id, cancellationToken);
        if (paymentId is not null)
        {
            await NotifyAsync(intake, MercadoPagoNotificationHandler.AuthorizedPaymentType, paymentId, cancellationToken);
        }

        return TypedResults.Ok(ApiResponse.Of(new DevCheckoutResult(preapproval.BackUrl)));
    }

    private static async Task<Ok<ApiResponse<DevCheckoutResult>>> RejectAsync(
        string preapprovalId,
        ICurrentUser user,
        FakeMercadoPagoGateway fake,
        IBillingSubscriptionsRepository subscriptions,
        WebhookIntake intake,
        CancellationToken cancellationToken)
    {
        var (preapproval, _) = await FindOwnPendingAsync(preapprovalId, user, fake, subscriptions, cancellationToken);
        await fake.UpdatePreapprovalStatusAsync(preapproval.Id, PreapprovalStatus.Cancelled, cancellationToken);
        await NotifyAsync(intake, MercadoPagoNotificationHandler.PreapprovalType, preapproval.Id, cancellationToken);
        return TypedResults.Ok(ApiResponse.Of(new DevCheckoutResult(preapproval.BackUrl)));
    }

    private static Task<bool> NotifyAsync(WebhookIntake intake, string type, string dataId, CancellationToken cancellationToken) =>
        intake.AcceptAsync($"dev-{Guid.NewGuid():N}", type, "updated", dataId, cancellationToken);

    private static async Task<(FakePreapprovalDocument Preapproval, BillingSubscriptionDocument Checkout)> FindOwnPendingAsync(
        string preapprovalId,
        ICurrentUser user,
        FakeMercadoPagoGateway fake,
        IBillingSubscriptionsRepository subscriptions,
        CancellationToken cancellationToken)
    {
        var found = await FindOwnAsync(preapprovalId, user, fake, subscriptions, cancellationToken);
        if (found.Preapproval.Status != PreapprovalStatus.Pending)
        {
            throw new ConflictException(BillingErrorCodes.PreapprovalNotPending, "This checkout was already completed or cancelled.");
        }

        return found;
    }

    private static async Task<(FakePreapprovalDocument Preapproval, BillingSubscriptionDocument Checkout)> FindOwnAsync(
        string preapprovalId,
        ICurrentUser user,
        FakeMercadoPagoGateway fake,
        IBillingSubscriptionsRepository subscriptions,
        CancellationToken cancellationToken)
    {
        var preapproval = await fake.GetDocumentAsync(preapprovalId, cancellationToken);
        var checkout = preapproval is null ? null : await subscriptions.FindAsync(preapproval.ExternalReference, cancellationToken);
        if (preapproval is null || checkout is null || checkout.MemberId != user.MemberId)
        {
            throw new NotFoundException(BillingErrorCodes.PreapprovalNotFound, "Checkout not found.");
        }

        return (preapproval, checkout);
    }
}
