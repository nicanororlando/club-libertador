using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Billing.Features.Subscriptions;

internal interface IBillingSubscriptionsRepository
{
    const int MaxPerMember = 50;

    Task InsertAsync(BillingSubscriptionDocument subscription, CancellationToken cancellationToken);

    Task<BillingSubscriptionDocument?> FindAsync(string subscriptionId, CancellationToken cancellationToken);

    Task<BillingSubscriptionDocument?> FindByPreapprovalIdAsync(string preapprovalId, CancellationToken cancellationToken);

    /// <summary>The member's subscriptions in <paramref name="statuses"/>, newest first (at most <see cref="MaxPerMember"/>).</summary>
    Task<IReadOnlyList<BillingSubscriptionDocument>> FindForMemberAsync(
        string memberId, IReadOnlyCollection<BillingSubscriptionStatus> statuses, CancellationToken cancellationToken);

    /// <summary>The member's newest subscriptions, any status (at most <paramref name="limit"/>).</summary>
    Task<IReadOnlyList<BillingSubscriptionDocument>> ListForMemberAsync(string memberId, int limit, CancellationToken cancellationToken);

    /// <summary>Records the preapproval Mercado Pago created for a checkout.</summary>
    Task SetPreapprovalAsync(string subscriptionId, string preapprovalId, string? checkoutUrl, DateTime now, CancellationToken cancellationToken);

    /// <summary>Applies <paramref name="update"/> if the subscription is still at <paramref name="expectedVersion"/>; <c>false</c> otherwise.</summary>
    Task<bool> TryUpdateAsync(
        string subscriptionId,
        long expectedVersion,
        UpdateDefinition<BillingSubscriptionDocument> update,
        DateTime now,
        IClientSessionHandle? session,
        CancellationToken cancellationToken);

    /// <summary>Paused subscriptions whose pause ended, after the cursor (<c>pausedUntil</c>, public id), oldest first.</summary>
    Task<IReadOnlyList<BillingSubscriptionDocument>> ListPauseEndedAsync(
        DateTime now, (DateTime PausedUntil, string PublicId)? after, int limit, CancellationToken cancellationToken);

    /// <summary>Subscriptions with <paramref name="status"/> created before <paramref name="createdBefore"/>, after the cursor, oldest first.</summary>
    Task<IReadOnlyList<BillingSubscriptionDocument>> ListByStatusAsync(
        BillingSubscriptionStatus status,
        DateTime createdBefore,
        (DateTime CreatedAt, string PublicId)? after,
        int limit,
        CancellationToken cancellationToken);

    /// <summary>Replaces the member id with <see cref="BillingCollections.DeletedMember"/> on every subscription of the member.</summary>
    Task AnonymizeMemberAsync(string memberId, DateTime now, CancellationToken cancellationToken);
}

internal sealed class BillingSubscriptionsRepository(IMongoDatabase database) : IBillingSubscriptionsRepository
{
    private static readonly FilterDefinitionBuilder<BillingSubscriptionDocument> Filter = Builders<BillingSubscriptionDocument>.Filter;
    private static readonly UpdateDefinitionBuilder<BillingSubscriptionDocument> Update = Builders<BillingSubscriptionDocument>.Update;

    private readonly IMongoCollection<BillingSubscriptionDocument> _subscriptions =
        database.GetCollection<BillingSubscriptionDocument>(BillingCollections.Subscriptions);

    public Task InsertAsync(BillingSubscriptionDocument subscription, CancellationToken cancellationToken) =>
        _subscriptions.InsertOneAsync(subscription, cancellationToken: cancellationToken);

    public async Task<BillingSubscriptionDocument?> FindAsync(string subscriptionId, CancellationToken cancellationToken) =>
        await _subscriptions.Find(s => s.PublicId == subscriptionId).FirstOrDefaultAsync(cancellationToken);

    public async Task<BillingSubscriptionDocument?> FindByPreapprovalIdAsync(string preapprovalId, CancellationToken cancellationToken) =>
        await _subscriptions.Find(s => s.MpPreapprovalId == preapprovalId).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<BillingSubscriptionDocument>> FindForMemberAsync(
        string memberId, IReadOnlyCollection<BillingSubscriptionStatus> statuses, CancellationToken cancellationToken) =>
        await _subscriptions.Find(Filter.Eq(s => s.MemberId, memberId) & Filter.In(s => s.Status, statuses))
            .SortByDescending(s => s.CreatedAt).ThenBy(s => s.PublicId)
            .Limit(IBillingSubscriptionsRepository.MaxPerMember)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BillingSubscriptionDocument>> ListForMemberAsync(string memberId, int limit, CancellationToken cancellationToken) =>
        await _subscriptions.Find(s => s.MemberId == memberId)
            .SortByDescending(s => s.CreatedAt).ThenBy(s => s.PublicId)
            .Limit(limit)
            .ToListAsync(cancellationToken);

    public Task SetPreapprovalAsync(
        string subscriptionId, string preapprovalId, string? checkoutUrl, DateTime now, CancellationToken cancellationToken) =>
        _subscriptions.UpdateOneAsync(
            s => s.PublicId == subscriptionId,
            Update.Set(s => s.MpPreapprovalId, preapprovalId).Set(s => s.CheckoutUrl, checkoutUrl).Set(s => s.UpdatedAt, now).Inc(s => s.Version, 1),
            cancellationToken: cancellationToken);

    public async Task<bool> TryUpdateAsync(
        string subscriptionId,
        long expectedVersion,
        UpdateDefinition<BillingSubscriptionDocument> update,
        DateTime now,
        IClientSessionHandle? session,
        CancellationToken cancellationToken)
    {
        var filter = Filter.Eq(s => s.PublicId, subscriptionId) & Filter.Eq(s => s.Version, expectedVersion);
        var full = Update.Combine(update, Update.Set(s => s.UpdatedAt, now).Inc(s => s.Version, 1));
        var result = session is null
            ? await _subscriptions.UpdateOneAsync(filter, full, cancellationToken: cancellationToken)
            : await _subscriptions.UpdateOneAsync(session, filter, full, cancellationToken: cancellationToken);
        return result.ModifiedCount > 0;
    }

    public async Task<IReadOnlyList<BillingSubscriptionDocument>> ListPauseEndedAsync(
        DateTime now, (DateTime PausedUntil, string PublicId)? after, int limit, CancellationToken cancellationToken)
    {
        var filter = Filter.Eq(s => s.Status, BillingSubscriptionStatus.Paused) & Filter.Lte(s => s.PausedUntil, now);
        if (after is { } cursor)
        {
            filter &= Filter.Gt(s => s.PausedUntil, cursor.PausedUntil)
                | (Filter.Eq(s => s.PausedUntil, cursor.PausedUntil) & Filter.Gt(s => s.PublicId, cursor.PublicId));
        }

        return await _subscriptions.Find(filter)
            .SortBy(s => s.PausedUntil).ThenBy(s => s.PublicId)
            .Limit(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BillingSubscriptionDocument>> ListByStatusAsync(
        BillingSubscriptionStatus status,
        DateTime createdBefore,
        (DateTime CreatedAt, string PublicId)? after,
        int limit,
        CancellationToken cancellationToken)
    {
        var filter = Filter.Eq(s => s.Status, status) & Filter.Lt(s => s.CreatedAt, createdBefore);
        if (after is { } cursor)
        {
            filter &= Filter.Gt(s => s.CreatedAt, cursor.CreatedAt)
                | (Filter.Eq(s => s.CreatedAt, cursor.CreatedAt) & Filter.Gt(s => s.PublicId, cursor.PublicId));
        }

        return await _subscriptions.Find(filter)
            .SortBy(s => s.CreatedAt).ThenBy(s => s.PublicId)
            .Limit(limit)
            .ToListAsync(cancellationToken);
    }

    public Task AnonymizeMemberAsync(string memberId, DateTime now, CancellationToken cancellationToken) =>
        _subscriptions.UpdateManyAsync(
            s => s.MemberId == memberId,
            Update.Set(s => s.MemberId, BillingCollections.DeletedMember).Set(s => s.UpdatedAt, now).Inc(s => s.Version, 1),
            cancellationToken: cancellationToken);
}

internal interface IBillingPaymentsRepository
{
    const int MaxExport = 1000;

    /// <summary>Inserts or updates the charge by Mercado Pago id; returns the status it had before (<c>null</c> when new).</summary>
    Task<BillingPaymentStatus?> UpsertAsync(BillingPaymentDocument payment, IClientSessionHandle session, CancellationToken cancellationToken);

    Task<(IReadOnlyList<BillingPaymentDocument> Items, long Total)> ListForMemberAsync(
        string memberId, int offset, int limit, CancellationToken cancellationToken);

    Task AnonymizeMemberAsync(string memberId, DateTime now, CancellationToken cancellationToken);
}

internal sealed class BillingPaymentsRepository(IMongoDatabase database) : IBillingPaymentsRepository
{
    private static readonly UpdateDefinitionBuilder<BillingPaymentDocument> Update = Builders<BillingPaymentDocument>.Update;

    private readonly IMongoCollection<BillingPaymentDocument> _payments =
        database.GetCollection<BillingPaymentDocument>(BillingCollections.Payments);

    public async Task<BillingPaymentStatus?> UpsertAsync(
        BillingPaymentDocument payment, IClientSessionHandle session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payment);
        var before = await _payments.FindOneAndUpdateAsync(
            session,
            Builders<BillingPaymentDocument>.Filter.Eq(p => p.MpPaymentId, payment.MpPaymentId),
            Update.Set(p => p.Status, payment.Status)
                .Set(p => p.AmountArs, payment.AmountArs)
                .Set(p => p.PaidAt, payment.PaidAt)
                .Set(p => p.UpdatedAt, payment.UpdatedAt)
                .SetOnInsert(p => p.PublicId, payment.PublicId)
                .SetOnInsert(p => p.MemberId, payment.MemberId)
                .SetOnInsert(p => p.SubscriptionId, payment.SubscriptionId)
                .SetOnInsert(p => p.Plan, payment.Plan)
                .SetOnInsert(p => p.CreatedAt, payment.CreatedAt),
            new FindOneAndUpdateOptions<BillingPaymentDocument> { IsUpsert = true, ReturnDocument = ReturnDocument.Before },
            cancellationToken);
        return before?.Status;
    }

    public async Task<(IReadOnlyList<BillingPaymentDocument> Items, long Total)> ListForMemberAsync(
        string memberId, int offset, int limit, CancellationToken cancellationToken)
    {
        var items = await _payments.Find(p => p.MemberId == memberId)
            .SortByDescending(p => p.PaidAt).ThenBy(p => p.PublicId)
            .Skip(offset)
            .Limit(limit)
            .ToListAsync(cancellationToken);
        var total = await _payments.CountDocumentsAsync(p => p.MemberId == memberId, cancellationToken: cancellationToken);
        return (items, total);
    }

    public Task AnonymizeMemberAsync(string memberId, DateTime now, CancellationToken cancellationToken) =>
        _payments.UpdateManyAsync(
            p => p.MemberId == memberId,
            Update.Set(p => p.MemberId, BillingCollections.DeletedMember).Set(p => p.UpdatedAt, now),
            cancellationToken: cancellationToken);
}

internal interface IBillingEventsRepository
{
    /// <summary>Inserts the notification; a repeated <c>notificationKey</c> throws a duplicate-key write error.</summary>
    Task InsertAsync(BillingEventDocument notification, IClientSessionHandle session, CancellationToken cancellationToken);

    Task MarkProcessedAsync(string notificationKey, string result, DateTime now, CancellationToken cancellationToken);
}

internal sealed class BillingEventsRepository(IMongoDatabase database) : IBillingEventsRepository
{
    private readonly IMongoCollection<BillingEventDocument> _events = database.GetCollection<BillingEventDocument>(BillingCollections.Events);

    public Task InsertAsync(BillingEventDocument notification, IClientSessionHandle session, CancellationToken cancellationToken) =>
        _events.InsertOneAsync(session, notification, cancellationToken: cancellationToken);

    public Task MarkProcessedAsync(string notificationKey, string result, DateTime now, CancellationToken cancellationToken) =>
        _events.UpdateOneAsync(
            e => e.NotificationKey == notificationKey,
            Builders<BillingEventDocument>.Update.Set(e => e.ProcessedAt, now).Set(e => e.Result, result),
            cancellationToken: cancellationToken);
}
