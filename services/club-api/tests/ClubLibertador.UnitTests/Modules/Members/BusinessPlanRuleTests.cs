using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;

namespace ClubLibertador.UnitTests.Modules.Members;

public sealed class BusinessPlanRuleTests
{
    private static readonly DateTime Until = new(2026, 3, 1, 3, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(SubscriptionStatus.Active)]
    [InlineData(SubscriptionStatus.PastDue)]
    public void PaidBusinessPlan_IsOpenEnded(SubscriptionStatus status) =>
        Assert.Equal(DateTime.MaxValue, BusinessPlanRule.Compute(Paid(status, PlanCode.Business), null));

    [Fact]
    public void CancelledBusinessPlan_EndsAtAccessUntil() =>
        Assert.Equal(Until, BusinessPlanRule.Compute(Paid(SubscriptionStatus.Cancelled, PlanCode.Premium, accessUntil: Until), null));

    [Fact]
    public void PausedOrCustomerPlan_IsNull()
    {
        Assert.Null(BusinessPlanRule.Compute(Paid(SubscriptionStatus.Paused, PlanCode.Business), null));
        Assert.Null(BusinessPlanRule.Compute(Paid(SubscriptionStatus.Active, PlanCode.Customer), null));
        Assert.Null(BusinessPlanRule.Compute(null, Complimentary(PlanCode.Customer, Until)));
        Assert.Null(BusinessPlanRule.Compute(null, null));
    }

    [Fact]
    public void Complimentary_EndsAtItsUntil() =>
        Assert.Equal(Until, BusinessPlanRule.Compute(Paid(SubscriptionStatus.Active, PlanCode.Customer), Complimentary(PlanCode.Business, Until)));

    [Fact]
    public void SeveralBranches_TakeTheLatestEnd()
    {
        var later = Until.AddMonths(2);

        Assert.Equal(later, BusinessPlanRule.Compute(Paid(SubscriptionStatus.Cancelled, PlanCode.Business, Until), Complimentary(PlanCode.Premium, later)));
        Assert.Equal(later, BusinessPlanRule.Compute(Paid(SubscriptionStatus.Cancelled, PlanCode.Business, later), Complimentary(PlanCode.Premium, Until)));
        Assert.Equal(DateTime.MaxValue, BusinessPlanRule.Compute(Paid(SubscriptionStatus.Active, PlanCode.Premium), Complimentary(PlanCode.Business, later)));
    }

    private static SubscriptionState Paid(SubscriptionStatus status, PlanCode plan, DateTime? accessUntil = null) =>
        new() { Status = status, Plan = plan, AccessUntil = accessUntil };

    private static ComplimentaryAccess Complimentary(PlanCode plan, DateTime until) => new() { Plan = plan, Until = until, GrantedBy = "admin" };
}
