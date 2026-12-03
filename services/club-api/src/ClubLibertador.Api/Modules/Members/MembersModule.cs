using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.Retention;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Modules.Members.Features.Account;
using ClubLibertador.Api.Modules.Members.Features.Admin;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Features.Plans;
using ClubLibertador.Api.Modules.Members.Features.Preferences;
using ClubLibertador.Api.Modules.Members.Features.Roles;
using ClubLibertador.Api.Modules.Members.Features.Seed;
using ClubLibertador.Api.Modules.Members.Public;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace ClubLibertador.Api.Modules.Members;

/// <summary>The members module: Members, plans, subscription state, entitlements and preferences. Other modules use only its <c>Public</c> namespace.</summary>
public static class MembersModule
{
    public static IServiceCollection AddMembersModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddSingleton<IIndexDefinitions, MembersIndexes>();
        services.AddSingleton<IMembersRepository, MembersRepository>();
        services.AddScoped<RequestMember>();
        services.AddScoped<ICallerResolver, MemberResolver>();
        services.AddSingleton<MemberDirectory>();
        services.AddSingleton<IEntitlements>(provider => provider.GetRequiredService<MemberDirectory>());
        services.AddSingleton<IMemberDirectory>(provider => provider.GetRequiredService<MemberDirectory>());
        services.AddScoped<MeService>();
        services.AddSingleton<BusinessEntitlementSync>();
        services.AddEventHandler<SubscriptionActivated, BillingEventsHandler>();
        services.AddEventHandler<SubscriptionPaused, BillingEventsHandler>();
        services.AddEventHandler<SubscriptionResumed, BillingEventsHandler>();
        services.AddEventHandler<PaymentSucceeded, BillingEventsHandler>();
        services.AddEventHandler<PaymentFailed, BillingEventsHandler>();
        services.AddEventHandler<SubscriptionCancelled, BillingEventsHandler>();

        services.AddOptions<PlansOptions>()
            .Configure(o => configuration.GetSection(PlansOptions.SectionName).Bind(o.Items))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<PlansOptions>, PlansOptionsValidator>();
        services.AddSingleton<IIndexDefinitions, PlansIndexes>();
        services.AddSingleton<PlanCatalog>();
        services.AddSingleton<IPlanCatalog>(provider => provider.GetRequiredService<PlanCatalog>());
        services.AddSingleton<IStartupSeed, PlansSeeder>();

        services.AddSingleton<IMigration, NameKeyMigration>();
        services.AddSingleton<IMigration, EmailExactMigration>();
        services.AddSingleton<IMigration, SubscriptionStatusIndexMigration>();
        services.AddSingleton<AdminMembersQueries>();
        services.AddScoped<AdminMembersService>();
        services.AddSingleton<IValidator<AdminMemberSearch>, AdminMemberSearchValidator>();
        services.AddSingleton<IValidator<ComplimentaryRequest>, ComplimentaryRequestValidator>();

        services.AddSingleton<AuditLog>();
        services.AddSingleton<AdminRoleService>();
        services.AddEventHandler<AdminRoleChanged, AdminRoleChangedHandler>();
        services.AddOptions<AdminBootstrapOptions>().Configure(o => AdminBootstrapOptions.Configure(o, configuration));
        services.AddHostedService<AdminBootstrapJob>();

        services.AddSingleton<IMemberDeletionsRepository, MemberDeletionsRepository>();
        services.AddSingleton<IMigration, CompletedDeletionSubjectMigration>();
        services.AddSingleton<IPersonalDataSource, MembersPersonalDataSource>();
        services.AddSingleton<PersonalDataExporter>();
        services.AddSingleton<AccountDeletionService>();
        services.AddEventHandler<MemberDeletionRequested, MemberDeletionRequestedHandler>();
        services.AddSingleton<IRetentionJob, MembersRetentionJob>();

        services.AddSingleton<IPreferencesRepository, PreferencesRepository>();
        services.AddSingleton<PreferencesService>();
        services.AddSingleton<IValidator<PreferencesRequest>, PreferencesRequestValidator>();
        services.AddSingleton<IMemberAudience, MemberAudience>();

        services.AddSingleton<ISeedContributor, MembersSeedContributor>();
        services.AddSingleton<ISeedContributor, MembersCapacitySeedContributor>();
        return services;
    }

    public static IEndpointRouteBuilder MapMembersEndpoints(this IEndpointRouteBuilder app) => app
        .MapMeEndpoints()
        .MapAccountEndpoints()
        .MapPlansEndpoints()
        .MapPreferencesEndpoints()
        .MapAdminMembersEndpoints();
}
