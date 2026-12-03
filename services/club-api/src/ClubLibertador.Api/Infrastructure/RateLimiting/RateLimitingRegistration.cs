namespace ClubLibertador.Api.Infrastructure.RateLimiting;

public static class RateLimitingRegistration
{
    public static IServiceCollection AddClubRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<RateLimitingOptions>()
            .Bind(configuration.GetSection(RateLimitingOptions.SectionName))
            .Validate(o => o.Policies.Values.All(p => p.PermitLimit > 0 && p.Window > TimeSpan.Zero),
                "Every rate-limit policy needs a positive PermitLimit and Window.")
            .Validate(o => o.StoreTimeout > TimeSpan.Zero, "RateLimiting:StoreTimeout must be positive.")
            .ValidateOnStart();
        services.AddSingleton<IRateLimiter, MongoRateLimiter>();
        return services;
    }
}
