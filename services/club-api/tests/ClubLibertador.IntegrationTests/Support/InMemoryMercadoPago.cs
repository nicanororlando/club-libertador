using System.Collections.Concurrent;
using ClubLibertador.Api.Modules.Billing.Features.MercadoPago;

namespace ClubLibertador.IntegrationTests.Support;

/// <summary>
/// Stands in for Mercado Pago in tests (no test calls the real API): preapprovals and charges in memory, every call recorded, and
/// <see cref="Unavailable"/> to simulate an outage (503 <c>payments_unavailable</c>).
/// </summary>
internal sealed class InMemoryMercadoPago : IMercadoPagoGateway
{
    private int _sequence;

    public ConcurrentDictionary<string, Preapproval> Preapprovals { get; } = new(StringComparer.Ordinal);

    public ConcurrentDictionary<string, AuthorizedPayment> Payments { get; } = new(StringComparer.Ordinal);

    public ConcurrentQueue<(PreapprovalRequest Request, string IdempotencyKey)> Created { get; } = new();

    public ConcurrentQueue<(string PreapprovalId, PreapprovalStatus Status)> StatusUpdates { get; } = new();

    public bool Unavailable { get; set; }

    /// <summary>Preapproval ids whose every call fails (an outage seen by one member only).</summary>
    public ConcurrentDictionary<string, bool> UnavailableFor { get; } = new(StringComparer.Ordinal);

    /// <summary>What happens elsewhere while Mercado Pago creates a preapproval (for example the member deleting the account).</summary>
    public Func<PreapprovalRequest, Task>? WhileCreating { get; set; }

    public async Task<Preapproval> CreatePreapprovalAsync(PreapprovalRequest request, string idempotencyKey, CancellationToken cancellationToken)
    {
        ThrowIfUnavailable();
        Created.Enqueue((request, idempotencyKey));
        if (WhileCreating is { } meanwhile)
        {
            await meanwhile(request);
        }

        var existing = Preapprovals.Values.FirstOrDefault(p => p.ExternalReference == request.ExternalReference);
        if (existing is not null)
        {
            return existing;
        }

        var id = $"pre-{Interlocked.Increment(ref _sequence)}-{Guid.NewGuid():N}"[..24];
        var preapproval = new Preapproval(
            id, request.ExternalReference, PreapprovalStatus.Pending, $"https://www.mercadopago.com.ar/subscriptions/checkout?preapproval_id={id}",
            request.AmountArs, request.StartDate, null);
        Preapprovals[id] = preapproval;
        return preapproval;
    }

    public Task<Preapproval?> GetPreapprovalAsync(string preapprovalId, CancellationToken cancellationToken)
    {
        ThrowIfUnavailable(preapprovalId);
        return Task.FromResult(Preapprovals.GetValueOrDefault(preapprovalId));
    }

    public Task<Preapproval?> FindPreapprovalAsync(string externalReference, CancellationToken cancellationToken)
    {
        ThrowIfUnavailable();
        return Task.FromResult(Preapprovals.Values.FirstOrDefault(p => p.ExternalReference == externalReference));
    }

    public Task UpdatePreapprovalStatusAsync(string preapprovalId, PreapprovalStatus status, CancellationToken cancellationToken)
    {
        ThrowIfUnavailable(preapprovalId);
        StatusUpdates.Enqueue((preapprovalId, status));
        SetStatus(preapprovalId, status);
        return Task.CompletedTask;
    }

    public Task<AuthorizedPayment?> GetAuthorizedPaymentAsync(string authorizedPaymentId, CancellationToken cancellationToken)
    {
        ThrowIfUnavailable();
        return Task.FromResult(Payments.GetValueOrDefault(authorizedPaymentId));
    }

    /// <summary>The member paid at Mercado Pago's checkout (or Mercado Pago changed the status by itself).</summary>
    public void SetStatus(string preapprovalId, PreapprovalStatus status, DateTimeOffset? nextPaymentDate = null) =>
        Preapprovals[preapprovalId] = Preapprovals[preapprovalId] with { Status = status, NextPaymentDate = nextPaymentDate };

    public AuthorizedPayment AddPayment(string preapprovalId, AuthorizedPaymentStatus status, DateTimeOffset date, int amountArs = 5900, string? id = null)
    {
        var payment = new AuthorizedPayment(id ?? Interlocked.Increment(ref _sequence).ToString(System.Globalization.CultureInfo.InvariantCulture), preapprovalId, amountArs, status, date);
        Payments[payment.Id] = payment;
        return payment;
    }

    public string PreapprovalFor(string checkoutId) => Preapprovals.Values.Single(p => p.ExternalReference == checkoutId).Id;

    /// <summary>An authorized preapproval as if a member had paid it (for seeding subscriptions directly in the database).</summary>
    public string AddAuthorized(string checkoutId, int amountArs = 5900)
    {
        var id = $"pre-auth-{Guid.NewGuid():N}"[..24];
        Preapprovals[id] = new Preapproval(id, checkoutId, PreapprovalStatus.Authorized, null, amountArs, null, null);
        return id;
    }

    private void ThrowIfUnavailable(string? preapprovalId = null)
    {
        if (Unavailable || (preapprovalId is not null && UnavailableFor.ContainsKey(preapprovalId)))
        {
            throw MercadoPagoRegistration.Unavailable();
        }
    }
}
