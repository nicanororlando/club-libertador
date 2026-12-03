using System.Reflection;
using NetArchTest.Rules;

namespace ClubLibertador.ArchitectureTests;

/// <summary>
/// Module boundaries from <c>.agent-os/product/architecture.md</c>: a module may use another module only
/// through its <c>Public</c> namespace, and only along an allowed edge.
/// </summary>
internal static class ModuleRules
{
    public const string ApiModulesNamespace = "ClubLibertador.Api.Modules";

    public static IReadOnlyDictionary<string, string[]> AllowedEdges { get; } = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["Members"] = [],
        ["Billing"] = ["Members"],
        ["Catalog"] = ["Members"],
        ["Redemption"] = ["Members", "Catalog"],
        ["Notifications"] = ["Members", "Catalog"],
    };

    /// <summary>Types of <paramref name="module"/> that depend on a type they may not use.</summary>
    public static IReadOnlyList<string> Violations(
        Assembly assembly, string modulesNamespace, string module, IReadOnlyCollection<string> allowedModules)
    {
        var forbidden = ForbiddenTypes(assembly, modulesNamespace, module, allowedModules);
        if (forbidden.Length == 0)
        {
            return [];
        }

        var result = Types.InAssembly(assembly)
            .That().ResideInNamespace($"{modulesNamespace}.{module}")
            .ShouldNot().HaveDependencyOnAny(forbidden)
            .GetResult();

        return result.IsSuccessful ? [] : [.. result.FailingTypeNames ?? []];
    }

    /// <summary>Types of <paramref name="layerNamespace"/> that depend on any module.</summary>
    public static IReadOnlyList<string> LayerViolations(Assembly assembly, string layerNamespace, string modulesNamespace)
    {
        var result = Types.InAssembly(assembly)
            .That().ResideInNamespace(layerNamespace)
            .ShouldNot().HaveDependencyOn(modulesNamespace)
            .GetResult();

        return result.IsSuccessful ? [] : [.. result.FailingTypeNames ?? []];
    }

    private static string[] ForbiddenTypes(
        Assembly assembly, string modulesNamespace, string module, IReadOnlyCollection<string> allowedModules) =>
        [.. assembly.GetTypes()
            .Where(type => type.FullName is not null && type.Namespace is not null)
            .Select(type => (Type: type, Owner: OwnerModule(type.Namespace!, modulesNamespace)))
            .Where(t => t.Owner is not null && t.Owner != module)
            .Where(t => !allowedModules.Contains(t.Owner!) || !IsPublic(t.Type.Namespace!, modulesNamespace, t.Owner!))
            .Select(t => t.Type.FullName!)];

    private static string? OwnerModule(string typeNamespace, string modulesNamespace)
    {
        var prefix = modulesNamespace + ".";
        if (!typeNamespace.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var rest = typeNamespace[prefix.Length..];
        var dot = rest.IndexOf('.', StringComparison.Ordinal);
        return dot < 0 ? rest : rest[..dot];
    }

    private static bool IsPublic(string typeNamespace, string modulesNamespace, string module)
    {
        var publicNamespace = $"{modulesNamespace}.{module}.Public";
        return typeNamespace == publicNamespace || typeNamespace.StartsWith(publicNamespace + ".", StringComparison.Ordinal);
    }
}
