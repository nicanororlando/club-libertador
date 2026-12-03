using ClubLibertador.Api.Infrastructure.DevAuth;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.Substitutes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace ClubLibertador.UnitTests.Infrastructure;

public sealed class DevSubstitutesTests
{
    [Fact]
    public void Active_NothingConfigured_IsEmpty() => Assert.Empty(DevSubstitutes.Active(Config()));

    [Fact]
    public void Active_ListsEveryEnabledSubstitute()
    {
        var configuration = Config(("DevAuth:Enabled", "true"), ("MercadoPago:Mode", "fake"), ("Media:Mode", "Local"));

        Assert.Equal(["DevAuth:Enabled=true", "MercadoPago:Mode=Fake", "Media:Mode=Local"], DevSubstitutes.Active(configuration));
    }

    [Theory]
    [InlineData("DevAuth:Enabled", "false")]
    [InlineData("MercadoPago:Mode", "Live")]
    [InlineData("Media:Mode", "Cloudinary")]
    public void Active_RealIntegrationSettings_AreNotSubstitutes(string key, string value) =>
        Assert.Empty(DevSubstitutes.Active(Config((key, value))));

    [Theory]
    [InlineData("Production")]
    [InlineData("N2a")]
    [InlineData("Testing")]
    public void EnsureAllowed_OutsideDevelopment_Throws(string environment)
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => DevSubstitutes.EnsureAllowed(Config(("Media:Mode", "Local")), new Environment(environment)));

        Assert.Contains("Media:Mode=Local", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EnsureAllowed_InDevelopment_ReturnsTheActiveOnes() =>
        Assert.Single(DevSubstitutes.EnsureAllowed(Config(("DevAuth:Enabled", "true")), new Environment("Development")));

    [Theory]
    [InlineData("DEPLOYMENT_ENVIRONMENT", "n2a")]
    [InlineData("DEPLOYMENT_ENVIRONMENT", "prod")]
    [InlineData("ORIGIN_SHARED_SECRET", "edge-secret")]
    [InlineData("Origin:SharedSecret", "edge-secret")]
    public void EnsureAllowed_InDevelopmentOnADeployedContainer_Throws(string marker, string value)
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => DevSubstitutes.EnsureAllowed(Config(("DevAuth:Enabled", "true"), (marker, value)), new Environment("Development")));

        Assert.Contains("DevAuth:Enabled=true", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("edge-secret", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("local")]
    [InlineData(" Local ")]
    [InlineData("")]
    public void EnsureAllowed_InDevelopmentOnALocalMachine_IsAllowed(string deploymentEnvironment) =>
        Assert.Single(DevSubstitutes.EnsureAllowed(
            Config(("Media:Mode", "Local"), ("DEPLOYMENT_ENVIRONMENT", deploymentEnvironment)), new Environment("Development")));

    [Fact]
    public void EnsureAllowed_NoSubstitutes_IsFineAnywhere() =>
        Assert.Empty(DevSubstitutes.EnsureAllowed(
            Config(("DEPLOYMENT_ENVIRONMENT", "prod"), ("ORIGIN_SHARED_SECRET", "edge-secret")), new Environment("Production")));

    [Theory]
    [InlineData(null, true, null)]
    [InlineData("http://localhost:5173/app", true, "http://localhost:5173")]
    [InlineData("https://clublibertador.com", true, "https://clublibertador.com")]
    [InlineData("ftp://clublibertador.com", false, "ftp://clublibertador.com")]
    [InlineData("clublibertador.com", false, null)]
    public void AppOptions_ValidatesAndDerivesTheOrigin(string? publicUrl, bool valid, string? origin)
    {
        var options = new AppOptions { PublicUrl = publicUrl };

        Assert.Equal((valid, origin), (AppOptions.IsValid(options), options.Origin));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("club-local-1234", true)]
    [InlineData("corta", false)]
    public void DevAuthOptions_DemoPasswordLength(string? password, bool valid) =>
        Assert.Equal(valid, DevAuthOptions.IsValid(new DevAuthOptions { DemoPassword = password }));

    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => KeyValuePair.Create(v.Key, (string?)v.Value))).Build();

    private sealed class Environment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "club-api";

        public string ContentRootPath { get; set; } = string.Empty;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

public sealed class DevAuthValidatorsTests
{
    private readonly DevSignUpRequestValidator _signUp = new();
    private readonly DevSignInRequestValidator _signIn = new();

    [Theory]
    [InlineData("ana@example.test", "12345678", "A", true)]
    [InlineData("ana@example.test", "1234567", "Ana", false)]
    [InlineData("ana@example.test", null, "Ana", false)]
    [InlineData("no-es-email", "12345678", "Ana", false)]
    [InlineData(null, "12345678", "Ana", false)]
    [InlineData("ana@example.test", "12345678", "   ", false)]
    public void SignUp_Rules(string? email, string? password, string? name, bool valid) =>
        Assert.Equal(valid, _signUp.Validate(new DevSignUpRequest(email, password, name)).IsValid);

    [Fact]
    public void SignUp_LongValues_AreRejected()
    {
        Assert.False(_signUp.Validate(new DevSignUpRequest("ana@example.test", new string('x', 129), "Ana")).IsValid);
        Assert.False(_signUp.Validate(new DevSignUpRequest("ana@example.test", "12345678", new string('x', 81))).IsValid);
        Assert.False(_signUp.Validate(new DevSignUpRequest(new string('a', 250) + "@x.io", "12345678", "Ana")).IsValid);
    }

    [Theory]
    [InlineData("ana@example.test", "x", true)]
    [InlineData("", "x", false)]
    [InlineData("ana@example.test", "", false)]
    public void SignIn_Rules(string email, string password, bool valid) =>
        Assert.Equal(valid, _signIn.Validate(new DevSignInRequest(email, password)).IsValid);
}
