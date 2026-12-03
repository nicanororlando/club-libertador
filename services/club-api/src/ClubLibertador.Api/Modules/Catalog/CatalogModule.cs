using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.Retention;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Modules.Catalog.Features.Admin;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;
using ClubLibertador.Api.Modules.Catalog.Features.Categories;
using ClubLibertador.Api.Modules.Catalog.Features.Discovery;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using ClubLibertador.Api.Modules.Catalog.Public;
using ClubLibertador.Api.Modules.Members.Public;
using FluentValidation;

namespace ClubLibertador.Api.Modules.Catalog;

/// <summary>The catalog module: Categories, businesses, their active promotion, feed and search. Other modules use only its <c>Public</c> namespace.</summary>
public static class CatalogModule
{
    public static IServiceCollection AddCatalogModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton<IIndexDefinitions, CategoriesIndexes>();
        services.AddSingleton<ICategoriesRepository, CategoriesRepository>();
        services.AddSingleton<ICategoryLocks, CategoryLocks>();
        services.AddSingleton<CategoryDefaultsSeeder>();
        services.AddSingleton<IStartupSeed>(provider => provider.GetRequiredService<CategoryDefaultsSeeder>());
        services.AddSingleton<CategoriesService>();
        services.AddSingleton<IValidator<CategoryRequest>, CategoryRequestValidator>();
        services.AddSingleton<ISeedContributor, CategoriesSeedContributor>();

        services.AddSingleton<IIndexDefinitions, BusinessesIndexes>();
        services.AddSingleton<IBusinessesRepository, BusinessesRepository>();
        services.AddSingleton<BusinessesService>();
        services.AddSingleton<IValidator<BusinessRequest>, BusinessRequestValidator>();
        services.AddSingleton<IBusinessDirectory, BusinessDirectory>();
        services.AddEventHandler<BusinessEntitlementChanged, BusinessEntitlementChangedHandler>();
        services.AddSingleton<IPersonalDataSource, CatalogPersonalDataSource>();
        services.AddSingleton<ISeedContributor, BusinessesSeedContributor>();

        services.AddSingleton<IIndexDefinitions, PromotionsIndexes>();
        services.AddSingleton<IMigration, RedemptionLimitMigration>();
        services.AddSingleton<IPromotionsRepository, PromotionsRepository>();
        services.AddSingleton<IImageUploadsRepository, ImageUploadsRepository>();
        services.AddSingleton<PromotionsService>();
        services.AddSingleton<IValidator<PromotionRequest>, PromotionRequestValidator>();
        services.AddSingleton<IValidator<PromotionImageRequest>, PromotionImageRequestValidator>();
        services.AddSingleton<PromotionJobs>();
        services.AddHostedService<PromotionJobsHostedService>();
        services.AddSingleton<ISeedContributor, PromotionsSeedContributor>();
        services.AddSingleton<ISeedContributor, CatalogCapacitySeedContributor>();
        services.AddSingleton<IRetentionJob, CatalogRetentionJob>();
        services.AddSingleton<IRetentionJob, ImageUploadsRetentionJob>();
        services.AddSingleton<ISeedContributor, CatalogRetentionSeedContributor>();

        services.AddSingleton<DiscoveryMetrics>();
        services.AddSingleton<DiscoveryService>();
        services.AddSingleton<IValidator<FeedQuery>, FeedQueryValidator>();

        services.AddSingleton<CatalogAudit>();
        services.AddSingleton<AdminCatalogQueries>();
        services.AddSingleton<AdminBusinessesService>();
        services.AddSingleton<AdminPromotionsService>();
        services.AddSingleton<IValidator<AdminBusinessSearch>, AdminBusinessSearchValidator>();
        services.AddSingleton<IValidator<AdminPromotionSearch>, AdminPromotionSearchValidator>();
        services.AddSingleton<IValidator<SuspendBusinessRequest>, SuspendBusinessRequestValidator>();
        services.AddSingleton<IValidator<AdminPromotionCreateRequest>, AdminPromotionCreateRequestValidator>();
        return services;
    }

    public static IEndpointRouteBuilder MapCatalogEndpoints(this IEndpointRouteBuilder app) => app
        .MapCategoriesEndpoints()
        .MapBusinessesEndpoints()
        .MapPromotionsEndpoints()
        .MapDiscoveryEndpoints()
        .MapAdminCatalogEndpoints();
}
