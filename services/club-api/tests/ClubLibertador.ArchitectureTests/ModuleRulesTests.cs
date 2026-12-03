using System.Reflection;
using ClubLibertador.ArchitectureTests.Fixtures.Modules.Billing;
using ClubLibertador.ArchitectureTests.Fixtures.Modules.Members;

namespace ClubLibertador.ArchitectureTests;

/// <summary>Proves the rule catches violations, using fixture modules in this assembly.</summary>
public sealed class ModuleRulesTests
{
    private const string FixtureModules = "ClubLibertador.ArchitectureTests.Fixtures.Modules";
    private static readonly Assembly Fixtures = typeof(ModuleRulesTests).Assembly;

    [Fact]
    public void Violations_InternalTypeOfAllowedModule_IsReported()
    {
        var violations = ModuleRules.Violations(Fixtures, FixtureModules, "Billing", ["Members"]);

        Assert.Contains(typeof(BillingUsingMemberInternals).FullName, violations);
        Assert.DoesNotContain(typeof(BillingUsingMemberPublic).FullName, violations);
    }

    [Fact]
    public void Violations_PublicTypeOfModuleWithoutEdge_IsReported()
    {
        var violations = ModuleRules.Violations(Fixtures, FixtureModules, "Members", []);

        Assert.Contains(typeof(MembersUsingBilling).FullName, violations);
    }

    [Fact]
    public void LayerViolations_SharedTypeUsingModule_IsReported()
    {
        var violations = ModuleRules.LayerViolations(Fixtures, "ClubLibertador.ArchitectureTests.Fixtures.Common", FixtureModules);

        Assert.Contains(typeof(Fixtures.Common.CommonUsingModule).FullName, violations);
    }
}
