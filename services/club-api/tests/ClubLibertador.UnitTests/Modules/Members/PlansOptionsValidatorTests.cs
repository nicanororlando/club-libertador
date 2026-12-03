using ClubLibertador.Api.Modules.Members.Features.Plans;

namespace ClubLibertador.UnitTests.Modules.Members;

public sealed class PlansOptionsValidatorTests
{
    private readonly PlansOptionsValidator _validator = new();

    [Fact]
    public void Validate_ThreePlansWithinLimits_Succeeds() => Assert.True(_validator.Validate(null, Valid()).Succeeded);

    [Fact]
    public void Validate_MissingPlan_Fails()
    {
        var options = Valid();
        options.Items.RemoveAt(2);

        AssertFails(options, "exactly the codes");
    }

    [Fact]
    public void Validate_DuplicateOrUnknownCode_Fails()
    {
        var duplicate = Valid();
        duplicate.Items[2].Code = "BUSINESS";
        var unknown = Valid();
        unknown.Items[0].Code = "GOLD";

        AssertFails(duplicate, "exactly the codes");
        AssertFails(unknown, "exactly the codes");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-100)]
    public void Validate_PriceNotPositive_Fails(int price)
    {
        var options = Valid();
        options.Items[0].PriceArs = price;

        AssertFails(options, "PriceArs");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(13)]
    public void Validate_FreeMonthsOutOfRange_Fails(int months)
    {
        var options = Valid();
        options.Items[1].FreeMonths = months;

        AssertFails(options, "FreeMonths");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(12)]
    public void Validate_FreeMonthsAtTheBounds_Succeeds(int months)
    {
        var options = Valid();
        options.Items[1].FreeMonths = months;

        Assert.True(_validator.Validate(null, options).Succeeded);
    }

    [Fact]
    public void Validate_MissingNameOrFeatures_Fails()
    {
        var noName = Valid();
        noName.Items[0].DisplayName = " ";
        var noFeatures = Valid();
        noFeatures.Items[1].Features.Clear();
        var blankFeature = Valid();
        blankFeature.Items[2].Features.Add(string.Empty);

        AssertFails(noName, "DisplayName");
        AssertFails(noFeatures, "DisplayName");
        AssertFails(blankFeature, "DisplayName");
    }

    private void AssertFails(PlansOptions options, string message)
    {
        var result = _validator.Validate(null, options);

        Assert.True(result.Failed);
        Assert.Contains(result.Failures!, f => f.Contains(message, StringComparison.Ordinal));
    }

    private static PlansOptions Valid()
    {
        var options = new PlansOptions();
        foreach (var (code, price, months) in new[] { ("CUSTOMER", 5900, 1), ("BUSINESS", 9900, 2), ("PREMIUM", 13000, 2) })
        {
            var plan = new PlanOptions { Code = code, DisplayName = code, PriceArs = price, FreeMonths = months };
            plan.Features.Add("Una ventaja");
            options.Items.Add(plan);
        }

        return options;
    }
}
