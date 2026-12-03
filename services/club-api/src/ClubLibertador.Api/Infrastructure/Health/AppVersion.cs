using System.Reflection;

namespace ClubLibertador.Api.Infrastructure.Health;

public static class AppVersion
{
    /// <summary>The commit SHA from the <c>SourceRevisionId</c> build property, or <c>local</c>.</summary>
    public static string Current { get; } = typeof(AppVersion).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == "SourceRevisionId")?.Value is { Length: > 0 } revision
            ? revision
            : "local";
}
