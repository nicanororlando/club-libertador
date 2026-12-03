using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Health;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.Jobs;
using ClubLibertador.Api.Infrastructure.Media;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Observability;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.Api.Infrastructure.Retention;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Infrastructure.Substitutes;
using ClubLibertador.Api.Modules.Billing;
using ClubLibertador.Api.Modules.Catalog;
using ClubLibertador.Api.Modules.Members;
using ClubLibertador.Api.Modules.Notifications;
using ClubLibertador.Api.Modules.Redemption;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseDefaultServiceProvider(o =>
{
    o.ValidateScopes = true;
    o.ValidateOnBuild = true;
});
builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.AddServerHeader = false;
    kestrel.Limits.MaxRequestBodySize = RequestGuardMiddleware.MaxBodyBytes;
});

builder.Services
    .AddClubHttp(builder.Configuration)
    .AddClubOpenApi()
    .AddClubAuth(builder.Configuration)
    .AddClubAuth0Management(builder.Configuration)
    .AddClubDevSubstitutes(builder.Configuration, builder.Environment)
    .AddClubMedia(builder.Configuration, builder.Environment)
    .AddClubMongo(builder.Configuration)
    .AddClubJobs()
    .AddClubRetention()
    .AddClubOutbox()
    .AddClubRateLimiting(builder.Configuration)
    .AddClubHealth()
    .AddClubTelemetry(builder.Configuration)
    .AddClubClientErrors()
    .AddClubSeed(builder.Configuration, builder.Environment);

builder.Services
    .AddMembersModule(builder.Configuration)
    .AddBillingModule(builder.Configuration)
    .AddCatalogModule(builder.Configuration)
    .AddRedemptionModule(builder.Configuration)
    .AddNotificationsModule(builder.Configuration);

var app = builder.Build();

app.UseClubPipeline();

app.MapHealthEndpoints();
app.MapClubOpenApi();
app.MapClientErrorEndpoints();
app.MapMembersEndpoints();
app.MapBillingEndpoints();
app.MapCatalogEndpoints();
app.MapRedemptionEndpoints();
app.MapNotificationsEndpoints();
app.MapSeedEndpoints();
app.MapRetentionEndpoints();
app.MapDevSubstituteEndpoints(app.Configuration);
app.MapApiFallback();

await app.RunAsync();

public partial class Program;
