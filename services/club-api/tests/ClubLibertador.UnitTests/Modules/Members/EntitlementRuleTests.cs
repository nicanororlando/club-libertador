using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using Microsoft.Extensions.Time.Testing;

namespace ClubLibertador.UnitTests.Modules.Members;

public sealed class EntitlementRuleTests
{
    private static readonly DateTimeOffset Start = new(2026, 3, 10, 15, 0, 0, TimeSpan.Zero);
    private readonly FakeTimeProvider _time = new(Start);

    private DateTimeOffset Now => _time.GetUtcNow();

    [Fact]
    public void Evaluate_NoSubscriptionNoComplimentary_IsNotEntitled()
    {
        var result = EntitlementRule.Evaluate(null, null, Now);

        Assert.False(result.Entitled);
        Assert.Null(result.EffectivePlan);
    }

    [Theory]
    [InlineData(SubscriptionStatus.Active)]
    [InlineData(SubscriptionStatus.PastDue)]
    public void Evaluate_ActiveOrPastDue_IsEntitledWithTheSubscriptionPlan(SubscriptionStatus status)
    {
        var result = EntitlementRule.Evaluate(Subscription(status, PlanCode.Business), null, Now);

        Assert.True(result.Entitled);
        Assert.True(result.Paid);
        Assert.Equal(PlanCode.Business, result.EffectivePlan);
    }

    [Fact]
    public void Evaluate_Paused_IsNotEntitled() =>
        Assert.False(EntitlementRule.Evaluate(Subscription(SubscriptionStatus.Paused, PlanCode.Customer), null, Now).Entitled);

    [Fact]
    public void Evaluate_CancelledUntilAccessEnds_IsEntitledThenNot()
    {
        var subscription = Subscription(SubscriptionStatus.Cancelled, PlanCode.Premium, accessUntil: Now.AddHours(1));

        var before = EntitlementRule.Evaluate(subscription, null, Now);
        _time.Advance(TimeSpan.FromHours(1));
        var after = EntitlementRule.Evaluate(subscription, null, Now);

        Assert.True(before.Entitled);
        Assert.Equal(PlanCode.Premium, before.EffectivePlan);
        Assert.False(after.Entitled);
        Assert.Null(after.EffectivePlan);
    }

    [Fact]
    public void Evaluate_CancelledWithoutAccessUntil_IsNotEntitled() =>
        Assert.False(EntitlementRule.Evaluate(Subscription(SubscriptionStatus.Cancelled, PlanCode.Customer), null, Now).Entitled);

    [Fact]
    public void Evaluate_ComplimentaryUntilItEnds_IsEntitledWithItsPlanThenNot()
    {
        var complimentary = Complimentary(PlanCode.Business, Now.AddDays(3));

        var before = EntitlementRule.Evaluate(null, complimentary, Now);
        _time.Advance(TimeSpan.FromDays(3));
        var after = EntitlementRule.Evaluate(null, complimentary, Now);

        Assert.True(before.Entitled);
        Assert.True(before.Complimentary);
        Assert.False(before.Paid);
        Assert.Equal(PlanCode.Business, before.EffectivePlan);
        Assert.False(after.Entitled);
    }

    [Fact]
    public void Evaluate_PaidAndComplimentary_UsesTheSubscriptionPlan()
    {
        var result = EntitlementRule.Evaluate(
            Subscription(SubscriptionStatus.Active, PlanCode.Customer), Complimentary(PlanCode.Premium, Now.AddDays(30)), Now);

        Assert.Equal(PlanCode.Customer, result.EffectivePlan);
        Assert.True(result.Paid);
        Assert.True(result.Complimentary);
    }

    [Fact]
    public void Evaluate_PausedWithComplimentary_UsesTheComplimentaryPlan()
    {
        var result = EntitlementRule.Evaluate(
            Subscription(SubscriptionStatus.Paused, PlanCode.Customer), Complimentary(PlanCode.Premium, Now.AddDays(30)), Now);

        Assert.True(result.Entitled);
        Assert.Equal(PlanCode.Premium, result.EffectivePlan);
    }

    private static SubscriptionState Subscription(SubscriptionStatus status, PlanCode plan, DateTimeOffset? accessUntil = null) =>
        new() { Status = status, Plan = plan, AccessUntil = accessUntil?.UtcDateTime };

    private static ComplimentaryAccess Complimentary(PlanCode plan, DateTimeOffset until) =>
        new() { Plan = plan, Until = until.UtcDateTime, GrantedBy = "admin-1" };
}
