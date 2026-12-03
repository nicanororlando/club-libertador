using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.Mongo;
using Microsoft.Extensions.Options;

namespace ClubLibertador.Api.Modules.Billing.Features.MercadoPago;

/// <summary>A Mercado Pago subscription's status ("preapproval" <c>status</c>).</summary>
public enum PreapprovalStatus
{
    Pending,
    Authorized,
    Paused,
    Cancelled,
}

/// <summary>The outcome of one charge of a subscription ("authorized payment" with its payment's status).</summary>
public enum AuthorizedPaymentStatus
{
    /// <summary>Scheduled, retrying, or in process: nothing to apply yet.</summary>
    Pending,
    Approved,
    Rejected,
    Refunded,
}

/// <summary>A subscription without an associated plan (<c>POST /preapproval</c>), one per checkout.</summary>
internal sealed record PreapprovalRequest(
    string ExternalReference, string Reason, string PayerEmail, string BackUrl, int AmountArs, DateTimeOffset StartDate);

internal sealed record Preapproval(
    string Id,
    string ExternalReference,
    PreapprovalStatus Status,
    string? InitPoint,
    int AmountArs,
    DateTimeOffset? StartDate,
    DateTimeOffset? NextPaymentDate);

internal sealed record AuthorizedPayment(string Id, string PreapprovalId, int AmountArs, AuthorizedPaymentStatus Status, DateTimeOffset Date);

/// <summary>
/// The Mercado Pago operations billing needs (spec 09): the real <see cref="MercadoPagoClient"/>, or locally (<c>MercadoPago:Mode = Fake</c>,
/// DEC-010) <see cref="FakeMercadoPagoGateway"/>. Failures throw 503 <c>payments_unavailable</c>.
/// </summary>
internal interface IMercadoPagoGateway
{
    /// <summary>Creates the preapproval (status <c>pending</c>); <paramref name="idempotencyKey"/> makes a retried create return the first one.</summary>
    Task<Preapproval> CreatePreapprovalAsync(PreapprovalRequest request, string idempotencyKey, CancellationToken cancellationToken);

    /// <summary>The preapproval, or <c>null</c> when Mercado Pago has none with that id.</summary>
    Task<Preapproval?> GetPreapprovalAsync(string preapprovalId, CancellationToken cancellationToken);

    /// <summary>The preapproval created for a checkout (<c>external_reference</c>), or <c>null</c>.</summary>
    Task<Preapproval?> FindPreapprovalAsync(string externalReference, CancellationToken cancellationToken);

    /// <summary>Pauses, resumes (<c>authorized</c>) or cancels the preapproval.</summary>
    Task UpdatePreapprovalStatusAsync(string preapprovalId, PreapprovalStatus status, CancellationToken cancellationToken);

    /// <summary>One charge of a subscription, or <c>null</c> when Mercado Pago has none with that id.</summary>
    Task<AuthorizedPayment?> GetAuthorizedPaymentAsync(string authorizedPaymentId, CancellationToken cancellationToken);
}

public sealed class MercadoPagoOptions
{
    public const string SectionName = "MercadoPago";
    public const string LiveMode = "Live";
    public const string FakeMode = "Fake";

    /// <summary><c>Live</c> (default, the real API) or <c>Fake</c> (local substitute, Development only; DEC-010).</summary>
    public string Mode { get; set; } = LiveMode;

    /// <summary><c>MERCADOPAGO_ACCESS_TOKEN</c> (secret store only); required in <c>Live</c> mode.</summary>
    public string? AccessToken { get; set; }

    /// <summary><c>MERCADOPAGO_WEBHOOK_SECRET</c>: the key of the webhooks' <c>x-signature</c>; required in <c>Live</c> mode.</summary>
    public string? WebhookSecret { get; set; }

    public bool IsFake => string.Equals(Mode, FakeMode, StringComparison.OrdinalIgnoreCase);

    internal static void Configure(MercadoPagoOptions options, IConfiguration configuration)
    {
        options.Mode = configuration[$"{SectionName}:Mode"] is { Length: > 0 } mode ? mode : LiveMode;
        options.AccessToken = ConfigurationAliases.Get(configuration, $"{SectionName}:AccessToken", "MERCADOPAGO_ACCESS_TOKEN");
        options.WebhookSecret = ConfigurationAliases.Get(configuration, $"{SectionName}:WebhookSecret", "MERCADOPAGO_WEBHOOK_SECRET");
    }

    internal static bool IsValid(MercadoPagoOptions options) =>
        options.IsFake
        || (string.Equals(options.Mode, LiveMode, StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(options.AccessToken)
            && !string.IsNullOrWhiteSpace(options.WebhookSecret));
}

internal static class MercadoPagoRegistration
{
    public const string ErrorCode = "payments_unavailable";
    public const string BaseAddress = "https://api.mercadopago.com/";

    public static DependencyUnavailableException Unavailable() =>
        new(ErrorCode, "Mercado Pago is unavailable. Try again in a few minutes.");

    public static IServiceCollection AddMercadoPago(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<MercadoPagoOptions>()
            .Configure(o => MercadoPagoOptions.Configure(o, configuration))
            .Validate(
                MercadoPagoOptions.IsValid,
                "MercadoPago:Mode must be Live or Fake; Live needs MERCADOPAGO_ACCESS_TOKEN and MERCADOPAGO_WEBHOOK_SECRET.")
            .Validate<IOptions<AppOptions>>(
                (_, app) => app.Value.Origin is not null,
                "Billing needs App:PublicUrl (APP_PUBLIC_URL) for the checkout's return URL.")
            .ValidateOnStart();

        var mode = new MercadoPagoOptions();
        MercadoPagoOptions.Configure(mode, configuration);
        if (mode.IsFake)
        {
            services.AddSingleton<IIndexDefinitions, FakeMercadoPagoIndexes>();
            services.AddSingleton<FakeMercadoPagoGateway>();
            services.AddSingleton<IMercadoPagoGateway>(provider => provider.GetRequiredService<FakeMercadoPagoGateway>());
        }
        else
        {
            services.AddHttpClient(MercadoPagoClient.HttpClientName, http => http.BaseAddress = new Uri(BaseAddress)).AddClubDefaults();
            services.AddSingleton<IMercadoPagoGateway, MercadoPagoClient>();
        }

        return services;
    }
}
