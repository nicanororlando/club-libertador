using Microsoft.Extensions.Options;
using MongoDB.Driver;
using MongoDB.Driver.Core.Extensions.DiagnosticSources;

namespace ClubLibertador.Api.Infrastructure.Mongo;

public static class MongoRegistration
{
    public const string ActivitySourceName = "MongoDB.Driver.Core.Extensions.DiagnosticSources";

    public static IServiceCollection AddClubMongo(this IServiceCollection services, IConfiguration configuration)
    {
        MongoConventions.Register();

        services.AddOptions<MongoOptions>()
            .Configure(o =>
            {
                configuration.GetSection("Mongo").Bind(o);
                o.ConnectionString = ConfigurationAliases.Get(configuration, "Mongo:ConnectionString", "MONGODB_URI") ?? string.Empty;
            })
            .ValidateDataAnnotations()
            .Validate(MongoOptions.HasValidTimeouts, "Mongo timeouts must be positive.")
            .Validate(MongoOptions.NamesDatabase, "Mongo:ConnectionString must be a MongoDB URI that names the database.")
            .ValidateOnStart();

        services.AddSingleton<IMongoClient>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<MongoOptions>>().Value;
            var settings = MongoClientSettings.FromConnectionString(options.ConnectionString);
            options.Apply(settings);
            settings.ClusterConfigurator = cluster => cluster.Subscribe(
                new DiagnosticsActivityEventSubscriber(new InstrumentationOptions { CaptureCommandText = false }));
            return new MongoClient(settings);
        });
        services.AddSingleton(provider =>
        {
            var options = provider.GetRequiredService<IOptions<MongoOptions>>().Value;
            return provider.GetRequiredService<IMongoClient>().GetDatabase(options.DatabaseName());
        });

        services.AddSingleton<IMongoUnitOfWork, MongoUnitOfWork>();
        services.AddSingleton(typeof(ReferenceDataSeeder<>));
        services.AddSingleton<IIndexDefinitions, InfrastructureIndexes>();
        services.AddSingleton<MigrationRunner>();
        services.AddHostedService<MongoStartupInitializer>();
        return services;
    }
}
