using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClubLibertador.Api.Common;
using Microsoft.Extensions.Options;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace ClubLibertador.Api.Modules.Billing.Features.MercadoPago;

/// <summary>
/// The Mercado Pago API (<c>https://api.mercadopago.com</c>, bearer <c>MERCADOPAGO_ACCESS_TOKEN</c>) through a named client with the standard
/// resilience handler (10 s attempt timeout, retries of reads only); creates carry <c>X-Idempotency-Key</c>. Every failure, timeout or
/// malformed body becomes 503 <c>payments_unavailable</c>; a missing resource is <c>null</c>.
/// </summary>
internal sealed partial class MercadoPagoClient(
    IHttpClientFactory httpClientFactory,
    IOptions<MercadoPagoOptions> options,
    ILogger<MercadoPagoClient> logger) : IMercadoPagoGateway
{
    public const string HttpClientName = "mercadopago";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public async Task<Preapproval> CreatePreapprovalAsync(PreapprovalRequest request, string idempotencyKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = new
        {
            reason = request.Reason,
            external_reference = request.ExternalReference,
            payer_email = request.PayerEmail,
            back_url = request.BackUrl,
            status = "pending",
            auto_recurring = new
            {
                frequency = 1,
                frequency_type = "months",
                start_date = request.StartDate.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
                transaction_amount = request.AmountArs,
                currency_id = "ARS",
            },
        };
        var created = await SendAsync<PreapprovalBody>(
            () =>
            {
                var message = new HttpRequestMessage(HttpMethod.Post, "preapproval") { Content = JsonContent.Create(body) };
                message.Headers.Add("X-Idempotency-Key", idempotencyKey);
                return message;
            },
            cancellationToken);
        return ToPreapproval(created ?? throw Malformed());
    }

    public async Task<Preapproval?> GetPreapprovalAsync(string preapprovalId, CancellationToken cancellationToken)
    {
        var found = await SendAsync<PreapprovalBody>(
            () => new HttpRequestMessage(HttpMethod.Get, $"preapproval/{Uri.EscapeDataString(preapprovalId)}"), cancellationToken);
        return found is null ? null : ToPreapproval(found);
    }

    public async Task<Preapproval?> FindPreapprovalAsync(string externalReference, CancellationToken cancellationToken)
    {
        var search = await SendAsync<SearchBody>(
            () => new HttpRequestMessage(
                HttpMethod.Get, $"preapproval/search?external_reference={Uri.EscapeDataString(externalReference)}&limit=1"),
            cancellationToken);
        return search?.Results is { Count: > 0 } results ? ToPreapproval(results[0]) : null;
    }

    public async Task UpdatePreapprovalStatusAsync(string preapprovalId, PreapprovalStatus status, CancellationToken cancellationToken)
    {
        var updated = await SendAsync<PreapprovalBody>(
            () => new HttpRequestMessage(HttpMethod.Put, $"preapproval/{Uri.EscapeDataString(preapprovalId)}")
            {
                Content = JsonContent.Create(new { status = StatusName(status) }),
            },
            cancellationToken);
        if (updated is null)
        {
            LogMissing(logger);
            throw MercadoPagoRegistration.Unavailable();
        }
    }

    public async Task<AuthorizedPayment?> GetAuthorizedPaymentAsync(string authorizedPaymentId, CancellationToken cancellationToken)
    {
        var found = await SendAsync<AuthorizedPaymentBody>(
            () => new HttpRequestMessage(HttpMethod.Get, $"authorized_payments/{Uri.EscapeDataString(authorizedPaymentId)}"), cancellationToken);
        if (found is null)
        {
            return null;
        }

        if (found.Id is null || string.IsNullOrEmpty(found.PreapprovalId))
        {
            throw Malformed();
        }

        return new AuthorizedPayment(
            found.Id.Value.ToString(CultureInfo.InvariantCulture),
            found.PreapprovalId,
            (int)Math.Round(found.TransactionAmount ?? 0m, MidpointRounding.AwayFromZero),
            PaymentStatus(found.Payment?.Status),
            found.DebitDate ?? found.DateCreated ?? throw Malformed());
    }

    internal static string StatusName(PreapprovalStatus status) => status switch
    {
        PreapprovalStatus.Pending => "pending",
        PreapprovalStatus.Authorized => "authorized",
        PreapprovalStatus.Paused => "paused",
        _ => "cancelled",
    };

    internal static AuthorizedPaymentStatus PaymentStatus(string? status) => status switch
    {
        "approved" => AuthorizedPaymentStatus.Approved,
        "rejected" or "cancelled" => AuthorizedPaymentStatus.Rejected,
        "refunded" or "charged_back" => AuthorizedPaymentStatus.Refunded,
        _ => AuthorizedPaymentStatus.Pending,
    };

    private Preapproval ToPreapproval(PreapprovalBody body)
    {
        PreapprovalStatus? status = body.Status switch
        {
            "pending" => PreapprovalStatus.Pending,
            "authorized" => PreapprovalStatus.Authorized,
            "paused" => PreapprovalStatus.Paused,
            "cancelled" => PreapprovalStatus.Cancelled,
            _ => null,
        };
        if (string.IsNullOrEmpty(body.Id) || status is null)
        {
            throw Malformed();
        }

        return new Preapproval(
            body.Id,
            body.ExternalReference ?? string.Empty,
            status.Value,
            body.InitPoint,
            (int)Math.Round(body.AutoRecurring?.TransactionAmount ?? 0m, MidpointRounding.AwayFromZero),
            body.AutoRecurring?.StartDate,
            body.NextPaymentDate);
    }

    /// <summary>The parsed body of a 2xx answer, <c>null</c> for 404; anything else throws 503.</summary>
    private async Task<T?> SendAsync<T>(Func<HttpRequestMessage> createRequest, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            using var request = createRequest();
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Value.AccessToken);
            using var http = httpClientFactory.CreateClient(HttpClientName);
            using var response = await http.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                LogFailedStatus(logger, (int)response.StatusCode);
                throw MercadoPagoRegistration.Unavailable();
            }

            return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken) ?? throw Malformed();
        }
        catch (JsonException exception)
        {
            LogMalformed(logger, exception);
            throw MercadoPagoRegistration.Unavailable();
        }
        catch (Exception exception) when (IsTransportFailure(exception, cancellationToken))
        {
            LogTransportFailure(logger, exception);
            throw MercadoPagoRegistration.Unavailable();
        }
    }

    private DependencyUnavailableException Malformed()
    {
        LogMalformedBody(logger);
        return MercadoPagoRegistration.Unavailable();
    }

    private static bool IsTransportFailure(Exception exception, CancellationToken cancellationToken) =>
        exception is HttpRequestException or TimeoutRejectedException or BrokenCircuitException
        || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Mercado Pago answered {Status}")]
    private static partial void LogFailedStatus(ILogger logger, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Mercado Pago unreachable or timed out")]
    private static partial void LogTransportFailure(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Mercado Pago returned a body that isn't valid JSON")]
    private static partial void LogMalformed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Mercado Pago returned a body without the expected fields")]
    private static partial void LogMalformedBody(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Mercado Pago has no preapproval to update")]
    private static partial void LogMissing(ILogger logger);

    private sealed record AutoRecurringBody(decimal? TransactionAmount, DateTimeOffset? StartDate);

    private sealed record PreapprovalBody(
        string? Id,
        string? Status,
        string? ExternalReference,
        string? InitPoint,
        DateTimeOffset? NextPaymentDate,
        AutoRecurringBody? AutoRecurring);

    private sealed record SearchBody(IReadOnlyList<PreapprovalBody>? Results);

    private sealed record PaymentBody(string? Status);

    private sealed record AuthorizedPaymentBody(
        long? Id,
        string? PreapprovalId,
        decimal? TransactionAmount,
        DateTimeOffset? DebitDate,
        DateTimeOffset? DateCreated,
        PaymentBody? Payment);
}
