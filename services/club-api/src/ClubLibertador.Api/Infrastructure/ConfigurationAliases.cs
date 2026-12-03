namespace ClubLibertador.Api.Infrastructure;

/// <summary>Reads a setting from its configuration key, or from the deployment's environment variable name.</summary>
internal static class ConfigurationAliases
{
    public static string? Get(IConfiguration configuration, string key, string environmentVariable)
    {
        var value = configuration[key];
        return string.IsNullOrWhiteSpace(value) ? configuration[environmentVariable] : value;
    }
}
