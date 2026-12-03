using System.Diagnostics.Metrics;
using System.Net;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Observability;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.Retention;
using ClubLibertador.Api.Modules.Billing.Features.Subscriptions;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using ClubLibertador.Api.Modules.Members.Features.Account;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.Api.Modules.Notifications.Features.Push;
using ClubLibertador.Api.Modules.Redemption.Features.Redemptions;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Infrastructure;

public sealed class RetentionFactory : ApiFactory
{
    public RetentionFactory() => WithoutHostedService<RetentionHostedService>().WithoutHostedService<OutboxBackgroundService>();
}

public sealed class RetentionTests(RetentionFactory factory) : IClassFixture<RetentionFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DateTime Now => factory.Time.GetUtcNow().UtcDateTime;

    [Fact]
    public async Task Redemptions_OlderThan24Months_LoseTheMemberButKeepTheAggregates()
    {
        var business = Guid.NewGuid().ToString();
        var cutoff = factory.Time.GetUtcNow().AddMonths(-24).UtcDateTime;
        var old = await SeedRedemptionAsync(business, cutoff.AddSeconds(-1));
        var older = await SeedRedemptionAsync(business, cutoff.AddDays(-40));
        var recent = await SeedRedemptionAsync(business, cutoff.AddMinutes(1));
        var before = await AggregatesAsync(business);

        await JobAsync<RedemptionRetentionJob>();
        var again = await JobAsync<RedemptionRetentionJob>();

        var stored = await factory.RedemptionRecords().Find(r => r.BusinessId == business).ToListAsync(Ct);
        Assert.All(stored.Where(r => r.PublicId != recent.PublicId), r =>
        {
            Assert.Equal((RedemptionDocument.Anonymized, RedemptionDocument.Anonymized), (r.MemberId, r.MemberDisplayName));
            Assert.Equal(RedemptionRetentionJob.AnonymizedCredentialPrefix + r.PublicId, r.CredentialId);
            Assert.Equal(Now, r.AnonymizedAt);
        });
        var kept = stored.Single(r => r.PublicId == recent.PublicId);
        Assert.Equal((recent.MemberId, recent.CredentialId, (DateTime?)null), (kept.MemberId, kept.CredentialId, kept.AnonymizedAt));
        Assert.Equal(before, await AggregatesAsync(business));
        Assert.Equal(0, again.Single().Count);
        Assert.Equal(new[] { old.PublicId, older.PublicId }.Order(StringComparer.Ordinal), stored.Where(r => r.AnonymizedAt is not null).Select(r => r.PublicId).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Billing_PaymentsAndEndedSubscriptionsOlderThan10Years_AreDeleted()
    {
        var cutoff = factory.Time.GetUtcNow().AddYears(-10).UtcDateTime;
        var oldPayment = await SeedPaymentAsync(cutoff.AddDays(-1));
        var keptPayment = await SeedPaymentAsync(cutoff.AddDays(1));
        var oldCancelled = await SeedSubscriptionAsync(BillingSubscriptionStatus.Cancelled, cutoff.AddDays(-1));
        var oldExpired = await SeedSubscriptionAsync(BillingSubscriptionStatus.Expired, cutoff.AddDays(-1));
        var oldButActive = await SeedSubscriptionAsync(BillingSubscriptionStatus.Active, cutoff.AddDays(-1));
        var recentCancelled = await SeedSubscriptionAsync(BillingSubscriptionStatus.Cancelled, cutoff.AddDays(1));

        var counts = await JobAsync<BillingRetentionJob>();

        var payments = factory.Database.GetCollection<BillingPaymentDocument>("billingPayments");
        var subscriptions = factory.Database.GetCollection<BillingSubscriptionDocument>("billingSubscriptions");
        Assert.False(await payments.Find(p => p.PublicId == oldPayment).AnyAsync(Ct));
        Assert.True(await payments.Find(p => p.PublicId == keptPayment).AnyAsync(Ct));
        var seeded = new[] { oldCancelled, oldExpired, oldButActive, recentCancelled };
        var left = await subscriptions.Find(s => seeded.Contains(s.PublicId)).Project(s => s.PublicId).ToListAsync(Ct);
        Assert.Equal(new[] { oldButActive, recentCancelled }.Order(StringComparer.Ordinal), left.Order(StringComparer.Ordinal));
        Assert.Contains(counts, c => c.Action == "payments_deleted" && c.Count >= 1);
    }

    [Fact]
    public async Task Catalog_PromotionsEndedOrDeletedOver12MonthsAgo_AreDeletedWithTheirImage()
    {
        var cutoff = factory.Time.GetUtcNow().AddMonths(-12).UtcDateTime;
        var storageId = factory.Images.Upload($"promotions/{Guid.NewGuid():N}").StorageId;
        var old = await SeedPromotionAsync(PromotionStatus.Ended, cutoff.AddDays(-1), storageId);
        var oldDeleted = await SeedPromotionAsync(PromotionStatus.Deleted, cutoff.AddDays(-30), null);
        var recent = await SeedPromotionAsync(PromotionStatus.Ended, cutoff.AddDays(1), null);

        var counts = await JobAsync<CatalogRetentionJob>();

        var left = await factory.Promotions().Find(p => new[] { old, oldDeleted, recent }.Contains(p.PublicId)).Project(p => p.PublicId).ToListAsync(Ct);
        Assert.Equal([recent], left);
        Assert.False(factory.Images.Stored.ContainsKey(storageId));
        Assert.Contains(counts, c => c.Action == "images_deleted" && c.Count >= 1);
    }

    [Fact]
    public async Task Catalog_ImageStorageDown_DeletesWhatItCouldAndFails()
    {
        var cutoff = factory.Time.GetUtcNow().AddMonths(-12).UtcDateTime;
        var promotion = await SeedPromotionAsync(PromotionStatus.Ended, cutoff.AddDays(-2), "unavailable-image");
        factory.Images.Unavailable = true;
        IReadOnlyList<RetentionJobResult>? results;
        try
        {
            results = await factory.Get<RetentionScheduler>().RunAsync(Ct);
        }
        finally
        {
            factory.Images.Unavailable = false;
        }

        Assert.True(results!.Single(r => r.Job == "catalog").Failed);
        Assert.All(results!.Where(r => r.Job != "catalog"), r => Assert.False(r.Failed));
        Assert.True(await factory.Promotions().Find(p => p.PublicId == promotion).AnyAsync(Ct));
        Assert.Contains(factory.Logs.Entries, e => e.Message.StartsWith("Retention job failed; Job=catalog", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ImageUploads_TicketsPastTheUploadWindow_AreDeletedWithTheImagesNoPromotionUses()
    {
        var old = Now.AddHours(-3);
        var abandoned = await SeedUploadAsync(old, uploaded: true);
        var neverUploaded = await SeedUploadAsync(old, uploaded: false);
        var attached = await SeedUploadAsync(old, uploaded: true, usedAt: old.AddMinutes(1), attach: true);
        var replaced = await SeedUploadAsync(old, uploaded: true, usedAt: old.AddMinutes(1));
        var fresh = await SeedUploadAsync(Now.AddMinutes(-90), uploaded: true);
        var seeded = new[] { abandoned, neverUploaded, attached, replaced, fresh };

        var counts = await JobAsync<ImageUploadsRetentionJob>();
        var again = await JobAsync<ImageUploadsRetentionJob>();

        var left = await Uploads().Find(u => seeded.Contains(u.StorageId)).Project(u => u.StorageId).ToListAsync(Ct);
        Assert.Equal([fresh], left);
        Assert.Equal(new[] { attached, fresh }.Order(StringComparer.Ordinal), factory.Images.Stored.Keys.Intersect(seeded).Order(StringComparer.Ordinal));
        Assert.Contains(counts, c => c.Action == "upload_tickets_deleted" && c.Count >= 4);
        Assert.Contains(counts, c => c.Action == "unused_uploads_deleted" && c.Count >= 3);
        Assert.All(again, c => Assert.Equal(0, c.Count));
        await Uploads().DeleteOneAsync(u => u.StorageId == fresh, Ct);
    }

    [Fact]
    public async Task ImageUploads_ImageStorageDown_KeepsTheTicketForTheNextRun()
    {
        var abandoned = await SeedUploadAsync(Now.AddHours(-3), uploaded: true);
        factory.Images.Unavailable = true;
        try
        {
            await Assert.ThrowsAsync<DependencyUnavailableException>(() => JobAsync<ImageUploadsRetentionJob>());
        }
        finally
        {
            factory.Images.Unavailable = false;
        }

        Assert.True(await Uploads().Find(u => u.StorageId == abandoned).AnyAsync(Ct));

        await JobAsync<ImageUploadsRetentionJob>();

        Assert.False(await Uploads().Find(u => u.StorageId == abandoned).AnyAsync(Ct));
        Assert.False(factory.Images.Stored.ContainsKey(abandoned));
    }

    [Fact]
    public async Task Notifications_SubscriptionsIdleFor180Days_AreDeleted()
    {
        var idle = await SeedSubscriptionAsync(Now.AddDays(-181));
        var active = await SeedSubscriptionAsync(Now.AddDays(-179));

        await JobAsync<NotificationsRetentionJob>();

        var left = await factory.Database.GetCollection<PushSubscriptionDocument>("pushSubscriptions")
            .Find(s => s.PublicId == idle || s.PublicId == active).Project(s => s.PublicId).ToListAsync(Ct);
        Assert.Equal([active], left);
    }

    [Fact]
    public async Task Members_DeletionIncompleteAfter24Hours_IsRetried_AndOverdueOnesGetARecord()
    {
        var stuck = await SeedDeletionAsync(Now.AddHours(-25));
        var fresh = await SeedDeletionAsync(Now.AddHours(-23));
        var overdue = await factory.SeedMemberAsync(m => m.DeletionRequestedAt = Now.AddDays(-31));

        var counts = await JobAsync<MembersRetentionJob>();

        Assert.Equal(1, await factory.CountEventsAsync(nameof(MemberDeletionRequested), stuck));
        Assert.Equal(0, await factory.CountEventsAsync(nameof(MemberDeletionRequested), fresh));
        Assert.Equal(1, await factory.CountEventsAsync(nameof(MemberDeletionRequested), overdue.PublicId));
        var record = await factory.Database.GetCollection<MemberDeletionDocument>("memberDeletions").Find(d => d.MemberId == overdue.PublicId).SingleAsync(Ct);
        Assert.Equal((overdue.AuthSubject, Now.AddDays(-31)), (record.AuthSubject, record.RequestedAt));
        Assert.Contains(counts, c => c.Action == "deletions_overdue" && c.Count >= 1);
        Assert.Contains(factory.Logs.Entries, e => e.Message.Contains($"MemberId={stuck}", StringComparison.Ordinal) && e.Message.StartsWith("Account deletion incomplete", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Scheduler_RunsOnceUnderTheLock_AndRecordsMetrics()
    {
        var business = Guid.NewGuid().ToString();
        await SeedRedemptionAsync(business, factory.Time.GetUtcNow().AddMonths(-30).UtcDateTime);
        var meter = factory.Get<ClubApiMeter>().Meter;
        var measurements = new List<(string Instrument, long Value, string? Job)>();
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (ReferenceEquals(instrument.Meter, meter) && instrument.Name.StartsWith("retention_", StringComparison.Ordinal))
                {
                    l.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) =>
        {
            lock (measurements)
            {
                measurements.Add((instrument.Name, value, tags.ToArray().FirstOrDefault(t => t.Key == "retention.job").Value as string));
            }
        });
        listener.Start();
        var locks = factory.Database.GetCollection<BsonDocument>("jobLocks");
        await locks.UpdateOneAsync(
            new BsonDocument("name", RetentionScheduler.LockName),
            new BsonDocument("$set", new BsonDocument { ["owner"] = "another-instance", ["lockedUntil"] = Now.AddMinutes(10) }),
            new UpdateOptions { IsUpsert = true },
            Ct);

        var whileLocked = await factory.Get<RetentionScheduler>().RunAsync(Ct);
        await locks.DeleteOneAsync(new BsonDocument("name", RetentionScheduler.LockName), Ct);
        var results = await factory.Get<RetentionScheduler>().RunAsync(Ct);

        Assert.Null(whileLocked);
        Assert.Equal(["billing", "catalog", "catalog-uploads", "members", "notifications", "redemption"], results!.Select(r => r.Job));
        List<(string Instrument, long Value, string? Job)> recorded;
        lock (measurements)
        {
            recorded = [.. measurements];
        }

        Assert.Contains(recorded, m => m.Instrument == "retention_processed_total" && m.Job == "redemption" && m.Value >= 1);
        Assert.Contains(factory.Logs.Entries, e => e.Message.StartsWith("Retention job ran; Job=redemption", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Indexes_SupportEveryRetentionQuery()
    {
        _ = factory.Server;

        Assert.Contains("anonymizedAt_redeemedAt", await IndexNamesAsync("redemptions"));
        Assert.Contains("paidAt", await IndexNamesAsync("billingPayments"));
        Assert.Contains("status_updatedAt", await IndexNamesAsync("billingSubscriptions"));
        Assert.Contains("status_endedAt", await IndexNamesAsync("promotions"));
        Assert.Contains("issuedAt_storageId", await IndexNamesAsync("imageUploads"));
        Assert.Contains("activeAt", await IndexNamesAsync("pushSubscriptions"));
    }

    [Theory]
    [InlineData("redemptions", """{ "anonymizedAt": null, "redeemedAt": { "$lt": { "$date": "2097-01-01T00:00:00Z" } } }""", null)]
    [InlineData("billingPayments", """{ "paidAt": { "$lt": { "$date": "2089-01-01T00:00:00Z" } } }""", null)]
    [InlineData("billingSubscriptions", """{ "status": { "$in": ["CANCELLED", "EXPIRED"] }, "updatedAt": { "$lt": { "$date": "2089-01-01T00:00:00Z" } } }""", null)]
    [InlineData("promotions", """{ "status": { "$in": ["ENDED", "DELETED"] }, "endedAt": { "$lt": { "$date": "2098-01-01T00:00:00Z" } } }""", null)]
    [InlineData("imageUploads", """{ "issuedAt": { "$lt": { "$date": "2099-01-01T00:00:00Z" } } }""", """{ "issuedAt": 1, "storageId": 1 }""")]
    [InlineData("pushSubscriptions", """{ "activeAt": { "$lt": { "$date": "2098-07-01T00:00:00Z" } } }""", null)]
    [InlineData("members", """{ "preferences.favoriteCategoryIds": "c-1", "preferences.notifyNewPromotions": true, "deletionRequestedAt": null }""", """{ "publicId": 1 }""")]
    public async Task NewQueries_UseAnIndex(string collection, string filter, string? sort)
    {
        _ = factory.Server;
        var find = new BsonDocument { ["find"] = collection, ["filter"] = BsonDocument.Parse(filter), ["limit"] = 500 };
        if (sort is not null)
        {
            find["sort"] = BsonDocument.Parse(sort);
        }

        var explain = await factory.Database.RunCommandAsync<BsonDocument>(new BsonDocument { ["explain"] = find, ["verbosity"] = "queryPlanner" }, cancellationToken: Ct);

        var plan = explain["queryPlanner"]["winningPlan"].ToJson();
        Assert.Contains("IXSCAN", plan, StringComparison.Ordinal);
        Assert.DoesNotContain("COLLSCAN", plan, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RunRoute_OutsideLocalAndN2a_IsNotMapped()
    {
        var admin = TestIdentity.NewMember(mfa: true);
        await factory.SeedMemberAsync(m => m.IsAdmin = true, admin);

        var response = await factory.CreateClientAs(admin).PostAsync(new Uri(RetentionRegistration.Path, UriKind.Relative), null, Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private async Task<IReadOnlyList<RetentionCount>> JobAsync<TJob>()
        where TJob : IRetentionJob =>
        await factory.Get<IEnumerable<IRetentionJob>>().OfType<TJob>().Single().RunAsync(new RetentionRun(factory.Time), Ct);

    private async Task<HashSet<string>> IndexNamesAsync(string collection) =>
        [.. (await (await factory.Database.GetCollection<BsonDocument>(collection).Indexes.ListAsync(Ct)).ToListAsync(Ct)).Select(i => i["name"].AsString)];

    private async Task<Dictionary<string, int>> AggregatesAsync(string business) =>
        (await factory.RedemptionRecords().Find(r => r.BusinessId == business).ToListAsync(Ct))
            .GroupBy(r => $"{r.BusinessId}|{r.PromotionId}|{r.RedeemedAt:yyyy-MM-dd}")
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

    private async Task<RedemptionDocument> SeedRedemptionAsync(string businessId, DateTime redeemedAt)
    {
        var redemption = new RedemptionDocument
        {
            PublicId = Guid.NewGuid().ToString(),
            BusinessId = businessId,
            BusinessName = "Café",
            PromotionId = "p-1",
            PromotionTitle = "2x1",
            MemberId = Guid.NewGuid().ToString(),
            MemberDisplayName = "Socia",
            DeviceId = "d-1",
            CredentialId = Guid.NewGuid().ToString("N"),
            RedeemedAt = redeemedAt,
        };
        await factory.RedemptionRecords().InsertOneAsync(redemption, cancellationToken: Ct);
        return redemption;
    }

    private async Task<string> SeedPaymentAsync(DateTime paidAt)
    {
        var id = Guid.NewGuid().ToString();
        await factory.Database.GetCollection<BillingPaymentDocument>("billingPayments").InsertOneAsync(
            new BillingPaymentDocument { PublicId = id, MemberId = "m", SubscriptionId = "s", MpPaymentId = id, PaidAt = paidAt, CreatedAt = paidAt, UpdatedAt = paidAt },
            cancellationToken: Ct);
        return id;
    }

    private async Task<string> SeedSubscriptionAsync(BillingSubscriptionStatus status, DateTime updatedAt)
    {
        var id = Guid.NewGuid().ToString();
        await factory.Database.GetCollection<BillingSubscriptionDocument>("billingSubscriptions").InsertOneAsync(
            new BillingSubscriptionDocument { PublicId = id, MemberId = "m", Status = status, CreatedAt = updatedAt, UpdatedAt = updatedAt },
            cancellationToken: Ct);
        return id;
    }

    private async Task<string> SeedPromotionAsync(PromotionStatus status, DateTime endedAt, string? storageId)
    {
        var id = Guid.NewGuid().ToString();
        await factory.Promotions().InsertOneAsync(
            new PromotionDocument
            {
                PublicId = id,
                BusinessId = Guid.NewGuid().ToString(),
                Status = status,
                EndedAt = endedAt,
                CreatedAt = endedAt.AddDays(-30),
                UpdatedAt = endedAt,
                Image = storageId is null ? null : new PromotionImage { StorageId = storageId },
            },
            cancellationToken: Ct);
        return id;
    }

    private IMongoCollection<ImageUploadDocument> Uploads() =>
        factory.Database.GetCollection<ImageUploadDocument>(PromotionCollections.ImageUploads);

    /// <summary>An upload ticket issued at <paramref name="issuedAt"/>; <paramref name="attach"/> makes its image the promotion's current one.</summary>
    private async Task<string> SeedUploadAsync(DateTime issuedAt, bool uploaded, DateTime? usedAt = null, bool attach = false)
    {
        var storageId = $"clublibertador/test/promotions/{Guid.NewGuid():N}";
        if (uploaded)
        {
            factory.Images.Upload(storageId);
        }

        var promotionId = await SeedPromotionAsync(PromotionStatus.Active, Now, attach ? storageId : $"{storageId}-current");
        await Uploads().InsertOneAsync(
            new ImageUploadDocument { StorageId = storageId, BusinessId = "b-1", PromotionId = promotionId, IssuedAt = issuedAt, UsedAt = usedAt },
            cancellationToken: Ct);
        return storageId;
    }

    private async Task<string> SeedSubscriptionAsync(DateTime activeAt)
    {
        var id = Guid.NewGuid().ToString();
        await factory.Database.GetCollection<PushSubscriptionDocument>("pushSubscriptions").InsertOneAsync(
            new PushSubscriptionDocument
            {
                PublicId = id,
                MemberId = "m",
                Endpoint = $"https://fcm.googleapis.com/fcm/send/{id}",
                CreatedAt = activeAt,
                ActiveAt = activeAt,
            },
            cancellationToken: Ct);
        return id;
    }

    private async Task<string> SeedDeletionAsync(DateTime requestedAt)
    {
        var memberId = Guid.NewGuid().ToString();
        await factory.Database.GetCollection<MemberDeletionDocument>("memberDeletions").InsertOneAsync(
            new MemberDeletionDocument { MemberId = memberId, AuthSubject = $"auth0|{memberId}", RequestedAt = requestedAt },
            cancellationToken: Ct);
        return memberId;
    }
}

/// <summary>A run cut short by its time budget resumes where it stopped (its own database, so the counts are exact).</summary>
public sealed class RetentionBudgetTests(RetentionFactory factory) : IClassFixture<RetentionFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Redemptions_BudgetForOneBatch_ProcessesFiveHundred_AndTheNextRunTheRest()
    {
        var old = factory.Time.GetUtcNow().AddMonths(-25).UtcDateTime;
        await factory.RedemptionRecords().InsertManyAsync(
            Enumerable.Range(0, RetentionRun.BatchSize + 1).Select(i => new RedemptionDocument
            {
                PublicId = Guid.NewGuid().ToString(),
                BusinessId = "b-1",
                MemberId = $"m-{i}",
                CredentialId = Guid.NewGuid().ToString("N"),
                RedeemedAt = old.AddMinutes(i),
            }),
            cancellationToken: Ct);
        var job = factory.Get<IEnumerable<IRetentionJob>>().OfType<RedemptionRetentionJob>().Single();
        var batches = 0;

        var first = await job.RunAsync(new RetentionRun(factory.Time.GetUtcNow(), () => batches++ < 1), Ct);
        var second = await job.RunAsync(new RetentionRun(factory.Time), Ct);

        Assert.Equal((500L, 1L), (first.Single().Count, second.Single().Count));
        Assert.Equal(0, await factory.RedemptionRecords().CountDocumentsAsync(r => r.AnonymizedAt == null, cancellationToken: Ct));
    }

    [Fact]
    public void Run_StopsWhenTheFiveMinuteBudgetIsSpent()
    {
        var run = new RetentionRun(factory.Time);

        Assert.True(run.HasTime);
        factory.Time.Advance(RetentionRun.Budget);
        Assert.False(run.HasTime);
    }
}
