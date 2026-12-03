using System.Reflection;

namespace ClubLibertador.ArchitectureTests;

public sealed class ModuleBoundaryTests
{
    private static readonly Assembly Api = typeof(Program).Assembly;

    [Fact]
    public void Members_UsesNoOtherModule() => AssertBoundary("Members");

    [Fact]
    public void Billing_UsesOnlyMembersPublic() => AssertBoundary("Billing");

    [Fact]
    public void Catalog_UsesOnlyMembersPublic() => AssertBoundary("Catalog");

    [Fact]
    public void Redemption_UsesOnlyMembersAndCatalogPublic() => AssertBoundary("Redemption");

    [Fact]
    public void Notifications_UsesOnlyMembersAndCatalogPublic() => AssertBoundary("Notifications");

    [Fact]
    public void Common_ReferencesNoModule() =>
        Assert.Empty(ModuleRules.LayerViolations(Api, "ClubLibertador.Api.Common", ModuleRules.ApiModulesNamespace));

    [Fact]
    public void Infrastructure_ReferencesNoModule() =>
        Assert.Empty(ModuleRules.LayerViolations(Api, "ClubLibertador.Api.Infrastructure", ModuleRules.ApiModulesNamespace));

    [Fact]
    public void AllowedEdges_CoverEveryModuleFolder()
    {
        var modules = Api.GetTypes()
            .Where(t => t.Name.EndsWith("Module", StringComparison.Ordinal)
                && t.Namespace?.StartsWith(ModuleRules.ApiModulesNamespace + ".", StringComparison.Ordinal) == true)
            .Select(t => t.Namespace![(ModuleRules.ApiModulesNamespace.Length + 1)..])
            .Order(StringComparer.Ordinal);

        Assert.Equal(ModuleRules.AllowedEdges.Keys.Order(StringComparer.Ordinal), modules);
    }

    private static void AssertBoundary(string module)
    {
        var violations = ModuleRules.Violations(Api, ModuleRules.ApiModulesNamespace, module, ModuleRules.AllowedEdges[module]);
        Assert.True(violations.Count == 0, $"{module} uses types it may not: {string.Join(", ", violations)}");
    }
}
