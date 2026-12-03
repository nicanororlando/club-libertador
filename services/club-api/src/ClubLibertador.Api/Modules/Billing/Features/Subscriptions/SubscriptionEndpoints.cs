using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.Api.Modules.Members.Public;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ClubLibertador.Api.Modules.Billing.Features.Subscriptions;

/// <summary>The member's own subscription and payments (<c>/users/me</c> only, so no other member's records are reachable).</summary>
internal static class SubscriptionEndpoints
{
    public const string SortPaidAt = "paidAt";

    private static readonly PagingOptions PaymentsPaging = new(
        DefaultLimit: 20, MaxLimit: 50, SortFields: [SortPaidAt], DefaultSort: "-" + SortPaidAt);

    public static IEndpointRouteBuilder MapSubscriptionEndpoints(this IEndpointRouteBuilder app)
    {
        var me = app.MapGroup("/api/v1/users/me")
            .WithTags("Billing")
            .RequireAuthorization(Policies.Member)
            .ProducesErrors(StatusCodes.Status401Unauthorized, StatusCodes.Status403Forbidden, StatusCodes.Status429TooManyRequests);

        me.MapPost("/subscription/checkout", CheckoutAsync)
            .WithName("startCheckout")
            .WithSummary("Starts a Mercado Pago subscription or a plan change; the free trial applies to the member's first subscription only")
            .Validate<CheckoutRequest>()
            .RequireRateLimit(RateLimitPolicies.Billing)
            .ProducesErrors(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status503ServiceUnavailable);

        me.MapPost("/subscription/sync", SyncAsync)
            .WithName("syncSubscription")
            .WithSummary("Re-reads the member's subscriptions from Mercado Pago and returns the current one (null without any)")
            .ProducesErrors(StatusCodes.Status409Conflict, StatusCodes.Status503ServiceUnavailable);

        me.MapPost("/subscription/pause", PauseAsync)
            .WithName("pauseSubscription")
            .WithSummary("Pauses the active subscription for 1 to 12 months")
            .Validate<PauseRequest>()
            .RequireRateLimit(RateLimitPolicies.Billing)
            .ProducesErrors(StatusCodes.Status400BadRequest, StatusCodes.Status409Conflict, StatusCodes.Status503ServiceUnavailable);

        me.MapPost("/subscription/resume", ResumeAsync)
            .WithName("resumeSubscription")
            .WithSummary("Resumes a paused subscription")
            .RequireRateLimit(RateLimitPolicies.Billing)
            .ProducesErrors(StatusCodes.Status409Conflict, StatusCodes.Status503ServiceUnavailable);

        me.MapDelete("/subscription", CancelAsync)
            .WithName("cancelSubscription")
            .WithSummary("Cancels the subscription (\"botón de baja\"); access stays until the paid period or trial ends")
            .RequireRateLimit(RateLimitPolicies.Billing)
            .ProducesErrors(StatusCodes.Status409Conflict, StatusCodes.Status503ServiceUnavailable);

        me.MapGet("/payments", ListPaymentsAsync)
            .WithName("listMyPayments")
            .WithSummary("Lists the member's charges, newest first")
            .WithPaging(PaymentsPaging)
            .ProducesErrors(StatusCodes.Status400BadRequest);

        return app;
    }

    private static async Task<Created<ApiResponse<CheckoutResponse>>> CheckoutAsync(
        CheckoutRequest request, ICurrentUser user, BillingService service, CancellationToken cancellationToken)
    {
        if (!UpperSnakeNames.TryParse<PlanCode>(request.Plan, out var plan))
        {
            throw new InvalidOperationException("The plan must be validated before the checkout.");
        }

        var checkout = await service.CheckoutAsync(user.MemberId!, plan, cancellationToken);
        return TypedResults.Created((string?)null, ApiResponse.Of(checkout));
    }

    private static async Task<Ok<ApiResponse<SubscriptionResponse?>>> SyncAsync(
        ICurrentUser user, BillingService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.SyncAsync(user.MemberId!, cancellationToken)));

    private static async Task<Ok<ApiResponse<SubscriptionResponse>>> PauseAsync(
        PauseRequest request, ICurrentUser user, BillingService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.PauseAsync(user.MemberId!, request.Months!.Value, cancellationToken)));

    private static async Task<Ok<ApiResponse<SubscriptionResponse>>> ResumeAsync(
        ICurrentUser user, BillingService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.ResumeAsync(user.MemberId!, cancellationToken)));

    private static async Task<Ok<ApiResponse<SubscriptionResponse>>> CancelAsync(
        ICurrentUser user, BillingService service, CancellationToken cancellationToken) =>
        TypedResults.Ok(ApiResponse.Of(await service.CancelAsync(user.MemberId!, cancellationToken)));

    private static async Task<Ok<ApiResponse<IReadOnlyList<PaymentResponse>>>> ListPaymentsAsync(
        PageRequest page, ICurrentUser user, BillingService service, HttpRequest request, CancellationToken cancellationToken)
    {
        var (items, total) = await service.ListPaymentsAsync(user.MemberId!, page, cancellationToken);
        return TypedResults.Ok(ApiResponse.Page(items, page.Offset, page.Limit, total, request));
    }
}
