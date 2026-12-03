using System.Net;
using System.Xml.Linq;
using ClubLibertador.IntegrationTests.Infrastructure;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.Extensions.Options;

namespace ClubLibertador.IntegrationTests;

public sealed class ProgramStartupTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Startup_WithValidConfiguration_BuildsTheContainerAndServesRequests()
    {
        var response = await factory.CreateClient().GetAsync(new Uri("/api/health/live", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("Auth0:Domain", "")]
    [InlineData("Auth0:Domain", "evil.example/path")]
    [InlineData("Auth0:Audience", "")]
    [InlineData("Auth0:ManagementDomain", "")]
    [InlineData("Auth0:ManagementDomain", "evil.example/path")]
    [InlineData("Mongo:ConnectionString", "mongodb://localhost:27017/")]
    [InlineData("Mongo:ConnectionString", "not-a-uri")]
    [InlineData("RateLimiting:Policies:default:PermitLimit", "0")]
    [InlineData("Credentials:SigningKey", "")]
    [InlineData("Credentials:SigningKey", "too-short-for-a-signing-key")]
    [InlineData("Credentials:SigningKeyPrevious", "too-short-for-a-signing-key")]
    public async Task Startup_WithInvalidSetting_FailsOnStart(string key, string value)
    {
        await using var invalid = new ApiFactory().WithSetting(key, value);
        await invalid.InitializeAsync();

        var exception = Record.Exception(() => invalid.CreateClient());

        Assert.IsType<OptionsValidationException>(Unwrap(exception));
    }

    [Fact]
    public async Task Startup_WithoutTheOriginSecretOutsideDevelopment_FailsNamingTheSetting()
    {
        await using var exposed = new ApiFactory().WithSetting("Origin:SharedSecret", string.Empty);
        await exposed.InitializeAsync();

        var exception = Unwrap(Record.Exception(() => exposed.CreateClient()));

        Assert.Contains("ORIGIN_SHARED_SECRET", Assert.IsType<OptionsValidationException>(exception).Message, StringComparison.Ordinal);
    }

    /// <summary>The image is built from the publish output: the local settings (substitutes on, the demo password) must never be in it.</summary>
    [Fact]
    public void PublishedOutput_ExcludesTheDevelopmentSettings()
    {
        var project = XDocument.Load(
            Path.Combine(OpenApiContractTests.ServiceRoot(), "src", "ClubLibertador.Api", "ClubLibertador.Api.csproj"));

        var settings = Assert.Single(project.Descendants("Content"), c => (string?)c.Attribute("Update") == "appsettings.Development.json");
        Assert.Equal("Never", (string?)settings.Attribute("CopyToPublishDirectory"));
    }

    private static Exception? Unwrap(Exception? exception) =>
        exception is AggregateException { InnerExceptions.Count: 1 } aggregate ? aggregate.InnerExceptions[0] : exception;
}
