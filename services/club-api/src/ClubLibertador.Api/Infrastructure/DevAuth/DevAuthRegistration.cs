using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Seed;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace ClubLibertador.Api.Infrastructure.DevAuth;

public sealed class DevAuthOptions
{
    public const string SectionName = "DevAuth";

    public bool Enabled { get; set; }

    /// <summary><c>DevAuth:DemoPassword</c>: the password of the seeded demo accounts (local only); without it the seed skips them.</summary>
    public string? DemoPassword { get; set; }

    internal static bool IsValid(DevAuthOptions options) =>
        string.IsNullOrEmpty(options.DemoPassword)
        || options.DemoPassword.Length is >= DevAuthLimits.PasswordMinLength and <= DevAuthLimits.PasswordMaxLength;
}

/// <summary>
/// The local identity admin: what the Auth0 Management API does for real accounts, over <c>devIdentities</c>. Sending the
/// verification email and syncing the admin flag are no-ops (local accounts are verified, and the role lives in <c>members</c>).
/// </summary>
internal sealed class DevIdentityAdmin(DevIdentityStore store) : IAuth0ManagementClient
{
    public async Task<bool> SendVerificationEmailAsync(string authSubject, CancellationToken cancellationToken) =>
        await store.FindBySubAsync(authSubject, cancellationToken) is not null;

    public async Task<bool> SetAdminAsync(string authSubject, bool isAdmin, CancellationToken cancellationToken) =>
        await store.FindBySubAsync(authSubject, cancellationToken) is not null;

    public Task<bool> DeleteUserAsync(string authSubject, CancellationToken cancellationToken) =>
        store.DeleteAsync(authSubject, cancellationToken);
}

public static class DevAuthRegistration
{
    /// <summary>The local identity provider in place of Auth0 (only through <c>AddClubDevSubstitutes</c>, Development only).</summary>
    public static IServiceCollection AddClubDevAuth(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DevAuthOptions>()
            .Bind(configuration.GetSection(DevAuthOptions.SectionName))
            .Validate(DevAuthOptions.IsValid, "DevAuth:DemoPassword must have 8 to 128 characters.")
            .Validate<IOptions<AppOptions>>(
                (_, app) => app.Value.Origin is not null,
                "DevAuth needs App:PublicUrl (APP_PUBLIC_URL) for the Origin check of its cookie routes.")
            .ValidateOnStart();

        services.AddSingleton<IIndexDefinitions, DevAuthIndexes>();
        services.AddSingleton<DevIdentityStore>();
        services.AddSingleton<DevSigningKeys>();
        services.AddSingleton<IStartupSeed>(provider => provider.GetRequiredService<DevSigningKeys>());
        services.AddSingleton<DevTokenIssuer>();
        services.AddSingleton<IPasswordHasher<DevIdentityDocument>, PasswordHasher<DevIdentityDocument>>();
        services.AddSingleton<DevAuthService>();
        services.AddSingleton<IValidator<DevSignUpRequest>, DevSignUpRequestValidator>();
        services.AddSingleton<IValidator<DevSignInRequest>, DevSignInRequestValidator>();
        services.Replace(ServiceDescriptor.Singleton<IAuth0ManagementClient, DevIdentityAdmin>());
        services.AddSingleton<ISeedContributor, DevIdentitiesSeedContributor>();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<DevSigningKeys>(DevTokenIssuer.UseForJwtBearer);
        return services;
    }
}

/// <summary>Creates the demo accounts' local identities with <c>DevAuth:DemoPassword</c> and publishes their subjects.</summary>
internal sealed partial class DevIdentitiesSeedContributor(
    DevAuthService service,
    DevIdentityStore store,
    IOptions<DevAuthOptions> options,
    ILogger<DevIdentitiesSeedContributor> logger) : ISeedContributor
{
    public string Name => "dev-identities";

    public int Order => SeedOrder.DevIdentities;

    public int Version => 1;

    public async Task<int> SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var password = options.Value.DemoPassword;
        if (string.IsNullOrEmpty(password))
        {
            LogNoPassword(logger);
            return 0;
        }

        var created = 0;
        foreach (var account in DemoAccounts.All)
        {
            var identity = await store.FindByEmailAsync(account.Email, cancellationToken);
            if (identity is null)
            {
                identity = await service.CreateIdentityAsync(account.Email, account.Name, password, cancellationToken);
                created += identity is null ? 0 : 1;
                identity ??= await store.FindByEmailAsync(account.Email, cancellationToken);
            }

            if (identity is not null)
            {
                context.Publish(DemoAccounts.IdentityKey(account), identity.Sub);
            }
        }

        return created;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "DevAuth:DemoPassword is not set; demo accounts not created")]
    private static partial void LogNoPassword(ILogger logger);
}
