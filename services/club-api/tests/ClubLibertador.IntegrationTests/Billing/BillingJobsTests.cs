using System.Net.Http.Json;
using ClubLibertador.Api.Modules.Billing.Features.MercadoPago;
using ClubLibertador.Api.Modules.Billing.Features.Subscriptions;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Billing;

/// <summary>The jobs run on their own factory (they scan every subscription, so other tests' data must not interfere).</summary>
public sealed class BillingJobsTests(BillingFactory factory) : IClassFixture<BillingFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Jobs_ResumeEndedPauses_ReconcileOpenSubscriptions_AndExpireStaleCheckouts()
    {
        var now = factory.Time.GetUtcNow().UtcDateTime;
        var member = await factory.SeedMemberAsync(m => m.Subscription = new SubscriptionState { Status = SubscriptionStatus.Paused, Plan = PlanCode.Business });
        var ended = await factory.SeedSubscriptionAsync(member.PublicId, BillingSubscriptionStatus.Paused, PlanCode.Business, s => s.PausedUntil = now.AddMinutes(-1));
        var stillPaused = await factory.SeedSubscriptionAsync(Guid.NewGuid().ToString(), BillingSubscriptionStatus.Paused, configure: s => s.PausedUntil = now.AddDays(3));
        factory.MercadoPago.SetStatus(stillPaused.MpPreapprovalId!, PreapprovalStatus.Paused);
        var cancelledRemotely = await factory.SeedSubscriptionAsync(Guid.NewGuid().ToString());
        factory.MercadoPago.SetStatus(cancelledRemotely.MpPreapprovalId!, PreapprovalStatus.Cancelled);
        var stale = await factory.SeedSubscriptionAsync(Guid.NewGuid().ToString(), BillingSubscriptionStatus.Pending, configure: s => s.CreatedAt = now.AddHours(-25));
        factory.MercadoPago.SetStatus(stale.MpPreapprovalId!, PreapprovalStatus.Pending);
        var neverCreated = await factory.SeedSubscriptionAsync(Guid.NewGuid().ToString(), BillingSubscriptionStatus.Pending, configure: s =>
        {
            factory.MercadoPago.Preapprovals.TryRemove(s.MpPreapprovalId!, out _);
            s.CreatedAt = now.AddHours(-30);
            s.MpPreapprovalId = null;
        });
        var fresh = await factory.SeedSubscriptionAsync(Guid.NewGuid().ToString(), BillingSubscriptionStatus.Pending, configure: s => s.CreatedAt = now.AddHours(-1));
        factory.MercadoPago.SetStatus(fresh.MpPreapprovalId!, PreapprovalStatus.Pending);
        var failing = await factory.SeedSubscriptionAsync(Guid.NewGuid().ToString());
        factory.MercadoPago.UnavailableFor[failing.MpPreapprovalId!] = true;
        var jobs = factory.Get<BillingJobs>();

        Assert.Equal(1, await jobs.ResumePauseEndedAsync(Ct));
        var reconciled = await jobs.ReconcileAsync(Ct);
        await factory.DrainOutboxAsync();

        Assert.Equal(BillingSubscriptionStatus.Active, (await factory.FindSubscriptionAsync(ended.PublicId)).Status);
        Assert.Contains((ended.MpPreapprovalId!, PreapprovalStatus.Authorized), factory.MercadoPago.StatusUpdates);
        Assert.Equal(SubscriptionStatus.Active, (await factory.FindMemberAsync(member.PublicId)).Subscription!.Status);
        Assert.Equal(BillingSubscriptionStatus.Paused, (await factory.FindSubscriptionAsync(stillPaused.PublicId)).Status);
        Assert.Equal(BillingSubscriptionStatus.Cancelled, (await factory.FindSubscriptionAsync(cancelledRemotely.PublicId)).Status);
        Assert.Equal(BillingSubscriptionStatus.Expired, (await factory.FindSubscriptionAsync(stale.PublicId)).Status);
        Assert.Contains((stale.MpPreapprovalId!, PreapprovalStatus.Cancelled), factory.MercadoPago.StatusUpdates);
        Assert.Equal(BillingSubscriptionStatus.Expired, (await factory.FindSubscriptionAsync(neverCreated.PublicId)).Status);
        Assert.Equal(BillingSubscriptionStatus.Pending, (await factory.FindSubscriptionAsync(fresh.PublicId)).Status);
        Assert.Equal(BillingSubscriptionStatus.Active, (await factory.FindSubscriptionAsync(failing.PublicId)).Status);
        Assert.True(reconciled >= 5);
    }

    [Fact]
    public async Task Jobs_AnotherInstanceHoldsTheLock_Skip()
    {
        var locks = factory.Database.GetCollection<BsonDocument>("jobLocks");
        await locks.UpdateOneAsync(
            new BsonDocument("name", BillingJobs.ResumeLock),
            new BsonDocument("$set", new BsonDocument { ["owner"] = "another-instance", ["lockedUntil"] = factory.Time.GetUtcNow().AddMinutes(5).UtcDateTime }),
            new UpdateOptions { IsUpsert = true },
            Ct);
        try
        {
            Assert.Null(await factory.Get<BillingJobs>().ResumePauseEndedAsync(Ct));
        }
        finally
        {
            await locks.DeleteOneAsync(new BsonDocument("name", BillingJobs.ResumeLock), Ct);
        }
    }
}

public sealed class BillingEventOrderingTests(BillingFactory factory) : IClassFixture<BillingFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task MembersHandler_OlderEventAfterANewerOne_IsIgnored_AndRedeliveryIsHarmless()
    {
        var member = await factory.SeedMemberAsync(m => m.Subscription = new SubscriptionState { Status = SubscriptionStatus.Active, Plan = PlanCode.Business });
        var at = factory.Time.GetUtcNow().UtcDateTime;
        var paidThrough = at.AddMonths(1);
        await using var scope = factory.Services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<BillingEventsHandler>();

        await handler.HandleAsync(new PaymentSucceeded(member.PublicId, PlanCode.Business, paidThrough, at, 5), Ct);
        await handler.HandleAsync(new PaymentFailed(member.PublicId, PlanCode.Business, at, 4), Ct);
        await handler.HandleAsync(new PaymentFailed(member.PublicId, PlanCode.Business, at.AddSeconds(-1), 9), Ct);
        await handler.HandleAsync(new PaymentSucceeded(member.PublicId, PlanCode.Business, paidThrough, at, 5), Ct);

        var stored = await factory.FindMemberAsync(member.PublicId);
        Assert.Equal((SubscriptionStatus.Active, paidThrough, 5L), (stored.Subscription!.Status, stored.Subscription.PaidThrough, stored.SubscriptionEventSequence));

        await handler.HandleAsync(new SubscriptionCancelled(member.PublicId, PlanCode.Business, at.AddDays(3), at.AddSeconds(1), 1), Ct);

        var cancelled = await factory.FindMemberAsync(member.PublicId);
        Assert.Equal((SubscriptionStatus.Cancelled, at.AddDays(3), paidThrough), (cancelled.Subscription!.Status, cancelled.Subscription.AccessUntil, cancelled.Subscription.PaidThrough));
        Assert.Equal(at.AddDays(3), cancelled.BusinessPlanUntil);
    }

    [Fact]
    public async Task MembersHandler_UnknownOrDeletedMember_IsSkipped()
    {
        var deleted = await factory.SeedMemberAsync(m => m.DeletionRequestedAt = factory.Time.GetUtcNow().UtcDateTime);
        await using var scope = factory.Services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<BillingEventsHandler>();
        var at = factory.Time.GetUtcNow().UtcDateTime;

        await handler.HandleAsync(new SubscriptionResumed(Guid.NewGuid().ToString(), PlanCode.Customer, at, 1), Ct);
        await handler.HandleAsync(new SubscriptionResumed(deleted.PublicId, PlanCode.Customer, at, 1), Ct);

        Assert.Null((await factory.FindMemberAsync(deleted.PublicId)).Subscription);
    }

    [Fact]
    public async Task BusinessEntitlement_FollowsComplimentaryGrantAndEnd()
    {
        var member = await factory.SeedMemberAsync();
        var admin = TestIdentity.NewMember(mfa: true);
        await factory.SeedMemberAsync(m => m.IsAdmin = true, admin);
        var client = factory.CreateClientAs(admin);
        var complimentary = new Uri($"/api/v1/admin/members/{member.PublicId}/complimentary", UriKind.Relative);

        await client.PostAsJsonAsync(complimentary, new { months = 2, plan = "BUSINESS" }, Ct);
        var granted = (await factory.FindMemberAsync(member.PublicId)).BusinessPlanUntil;
        await client.DeleteAsync(complimentary, Ct);

        Assert.Equal(factory.Time.GetUtcNow().AddMonths(2).UtcDateTime, granted);
        Assert.Null((await factory.FindMemberAsync(member.PublicId)).BusinessPlanUntil);
        Assert.Equal(2, await factory.CountEventsAsync(nameof(BusinessEntitlementChanged), member.PublicId));
    }

    [Fact]
    public async Task BusinessEntitlement_PublishedOnlyWhenItChanges()
    {
        var member = await factory.SeedMemberAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<BillingEventsHandler>();
        var at = factory.Time.GetUtcNow().UtcDateTime;

        await handler.HandleAsync(new SubscriptionActivated(member.PublicId, PlanCode.Premium, null, null, at, 1), Ct);
        await handler.HandleAsync(new PaymentSucceeded(member.PublicId, PlanCode.Premium, at.AddMonths(1), at, 2), Ct);
        await handler.HandleAsync(new SubscriptionPaused(member.PublicId, PlanCode.Premium, at.AddMonths(2), at, 3), Ct);

        Assert.Equal(2, await factory.CountEventsAsync(nameof(BusinessEntitlementChanged), member.PublicId));
        Assert.Null((await factory.FindMemberAsync(member.PublicId)).BusinessPlanUntil);
    }
}

/// <summary>The jobs' hosted service on the fake clock (Mercado Pago in memory).</summary>
public sealed class ScheduledJobsFactory : ApiFactory;

public sealed class ScheduledJobsTests(ScheduledJobsFactory factory) : IClassFixture<ScheduledJobsFactory>
{
    [Fact]
    public async Task Midnight_ResumesThePausesThatEnded()
    {
        _ = factory.Server;
        var now = factory.Time.GetUtcNow();
        var paused = await factory.SeedSubscriptionAsync(
            Guid.NewGuid().ToString(), BillingSubscriptionStatus.Paused, configure: s => s.PausedUntil = now.AddHours(1).UtcDateTime);

        factory.Time.Advance(BillingJobs.NextRun(now, BillingJobs.ResumeAt) - now);

        var status = BillingSubscriptionStatus.Paused;
        for (var read = 0; read < 500 && status == BillingSubscriptionStatus.Paused; read++)
        {
            status = (await factory.FindSubscriptionAsync(paused.PublicId)).Status;
        }

        Assert.Equal(BillingSubscriptionStatus.Active, status);
    }
}
