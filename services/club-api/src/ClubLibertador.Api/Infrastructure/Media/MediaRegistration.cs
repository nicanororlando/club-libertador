using ClubLibertador.Api.Infrastructure.Http;
using Microsoft.Extensions.Options;

namespace ClubLibertador.Api.Infrastructure.Media;

public sealed class MediaOptions
{
    public const string SectionName = "Media";
    public const string CloudinaryMode = "Cloudinary";
    public const string LocalMode = "Local";

    /// <summary><c>Cloudinary</c> (default) or <c>Local</c> (local substitute, Development only; DEC-010).</summary>
    public string Mode { get; set; } = CloudinaryMode;

    /// <summary><c>CLOUDINARY_URL</c> (<c>cloudinary://{api_key}:{api_secret}@{cloud_name}</c>, secret store only); required in Cloudinary mode.</summary>
    public string? CloudinaryUrl { get; set; }

    /// <summary>The folder segment per environment (<c>DEPLOYMENT_ENVIRONMENT</c>: local, n2a, prod).</summary>
    public string Environment { get; set; } = "local";

    /// <summary>Local mode: the directory of the files, relative to the content root (<c>services/club-api/.local-media</c>).</summary>
    public string LocalRoot { get; set; } = "../../.local-media";

    public bool IsLocal => string.Equals(Mode, LocalMode, StringComparison.OrdinalIgnoreCase);

    public string Folder => $"clublibertador/{Environment}";

    internal static void Configure(MediaOptions options, IConfiguration configuration)
    {
        options.Mode = configuration[$"{SectionName}:Mode"] is { Length: > 0 } mode ? mode : CloudinaryMode;
        options.CloudinaryUrl = ConfigurationAliases.Get(configuration, $"{SectionName}:CloudinaryUrl", "CLOUDINARY_URL");
        options.Environment = ConfigurationAliases.Get(configuration, $"{SectionName}:Environment", "DEPLOYMENT_ENVIRONMENT") is { Length: > 0 } env
            ? env.Trim().ToLowerInvariant()
            : "local";
        if (configuration[$"{SectionName}:LocalRoot"] is { Length: > 0 } root)
        {
            options.LocalRoot = root;
        }
    }

    internal static bool IsValid(MediaOptions options) =>
        options.IsLocal
        || (string.Equals(options.Mode, CloudinaryMode, StringComparison.OrdinalIgnoreCase) && CloudinaryAccount.TryParse(options.CloudinaryUrl, out _));
}

/// <summary>The parts of <c>CLOUDINARY_URL</c>.</summary>
internal sealed record CloudinaryAccount(string ApiKey, string ApiSecret, string CloudName)
{
    /// <summary>The account, or empty values when the URL is invalid (options validation fails startup first).</summary>
    public static CloudinaryAccount ParseOrEmpty(string? url) => TryParse(url, out var account) ? account : account;

    public static bool TryParse(string? url, out CloudinaryAccount account)
    {
        account = new CloudinaryAccount(string.Empty, string.Empty, string.Empty);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "cloudinary" || string.IsNullOrEmpty(uri.Host))
        {
            return false;
        }

        var credentials = uri.UserInfo.Split(':', 2);
        if (credentials.Length != 2 || credentials[0].Length == 0 || credentials[1].Length == 0)
        {
            return false;
        }

        account = new CloudinaryAccount(Uri.UnescapeDataString(credentials[0]), Uri.UnescapeDataString(credentials[1]), uri.Host);
        return true;
    }
}

public static class MediaRegistration
{
    /// <summary>Registers <see cref="IImageStorage"/>: Cloudinary (named client with the standard resilience handler) or the local disk.</summary>
    public static IServiceCollection AddClubMedia(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        services.AddOptions<MediaOptions>()
            .Configure(o => MediaOptions.Configure(o, configuration))
            .Validate(MediaOptions.IsValid, "Media:Mode must be Cloudinary or Local; Cloudinary needs CLOUDINARY_URL (cloudinary://key:secret@cloud).")
            .ValidateOnStart();

        var mode = new MediaOptions();
        MediaOptions.Configure(mode, configuration);
        if (mode.IsLocal)
        {
            var root = Path.GetFullPath(Path.Combine(environment.ContentRootPath, mode.LocalRoot));
            services.AddSingleton(provider => new LocalImageStorage(root, mode.Folder, provider.GetRequiredService<TimeProvider>()));
            services.AddSingleton<IImageStorage>(provider => provider.GetRequiredService<LocalImageStorage>());
        }
        else
        {
            services.AddHttpClient(CloudinaryImageStorage.HttpClientName, (provider, http) =>
                {
                    var options = provider.GetRequiredService<IOptions<MediaOptions>>().Value;
                    var account = CloudinaryAccount.ParseOrEmpty(options.CloudinaryUrl);
                    http.BaseAddress = new Uri($"{CloudinaryImageStorage.ApiBase}{Uri.EscapeDataString(account.CloudName)}/");
                })
                .AddClubDefaults();
            services.AddSingleton<IImageStorage, CloudinaryImageStorage>();
        }

        return services;
    }
}
