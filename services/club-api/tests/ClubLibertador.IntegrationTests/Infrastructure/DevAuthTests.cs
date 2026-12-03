using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.DevAuth;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.Media;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Infrastructure.Substitutes;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Features.Roles;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Infrastructure;

public sealed class DevAuthTests(DevAuthApiFactory factory) : IClassFixture<DevAuthApiFactory>
{
    private static readonly Uri SignUp = new(DevAuthEndpoints.SignUpPath, UriKind.Relative);
    private static readonly Uri SignIn = new(DevAuthEndpoints.SignInPath, UriKind.Relative);
    private static readonly Uri Session = new(DevAuthEndpoints.SessionPath, UriKind.Relative);
    private static readonly Uri SignOut = new(DevAuthEndpoints.SignOutPath, UriKind.Relative);
    private static readonly Uri Me = new("/api/v1/users/me", UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Factory_UsesItsOwnTestDatabase() =>
        Assert.Equal(factory.DatabaseName, factory.Database.DatabaseNamespace.DatabaseName);

    [Fact]
    public async Task SignUp_NewEmail_Returns201WithTokenAndTheSessionCookie()
    {
        var email = NewEmail();

        var response = await Client().PostAsJsonAsync(SignUp, new { email, password = "clave-segura-1", name = " Ana Gómez " }, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var token = await ApiJson.ContentAsync<DevAccessToken>(response);
        Assert.False(string.IsNullOrEmpty(token.AccessToken));
        Assert.Equal(900, token.ExpiresIn);
        var cookie = SessionCookieHeader(response);
        foreach (var attribute in new[] { "httponly", "secure", "samesite=strict", "path=/", "max-age=604800" })
        {
            Assert.Contains(attribute, cookie, StringComparison.OrdinalIgnoreCase);
        }

        var stored = await FindIdentityAsync(email);
        Assert.StartsWith("dev|", stored.Sub, StringComparison.Ordinal);
        Assert.Equal("Ana Gómez", stored.Name);
        Assert.DoesNotContain("clave-segura-1", stored.PasswordHash, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Token_IsAcceptedByUsersMe_AndCreatesTheVerifiedMember()
    {
        var email = NewEmail();
        var token = await SignUpAsync(email, name: "Socia Local");

        var response = await factory.CreateClientWithToken(token.AccessToken).GetAsync(Me, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await ApiJson.ContentAsync<MeResponse>(response);
        Assert.Equal((email, true, "Socia Local"), (me.Email, me.EmailVerified, me.DisplayName));
        var identity = await FindIdentityAsync(email);
        Assert.Equal(me.Id, (await factory.FindBySubjectAsync(identity.Sub)).PublicId);
    }

    [Fact]
    public async Task Token_CountsAsMfa_SoAdminRoutesWork()
    {
        var email = NewEmail();
        var token = await SignUpAsync(email);
        var client = factory.CreateClientWithToken(token.AccessToken);
        await client.GetAsync(Me, Ct);
        await factory.Members().UpdateOneAsync(
            m => m.Email == email, Builders<MemberDocument>.Update.Set(m => m.IsAdmin, true), cancellationToken: Ct);

        var response = await client.GetAsync(new Uri("/api/v1/admin/stats/members", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Token_SignedByAnotherKey_Returns401()
    {
        var forged = TestTokens.Create(
            subject: "dev|forged",
            issuer: DevTokenIssuer.Issuer,
            key: new RsaSecurityKey(System.Security.Cryptography.RSA.Create(2048)) { KeyId = "attacker" });

        var response = await factory.CreateClientWithToken(forged).GetAsync(Me, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task SignUp_TakenEmailInAnotherCase_Returns409()
    {
        var email = NewEmail();
        await SignUpAsync(email);

        var response = await Client().PostAsJsonAsync(SignUp, new { email = email.ToUpperInvariant(), password = "otra-clave-1", name = "Otro" }, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Conflict, DevAuthErrorCodes.EmailTaken);
    }

    [Fact]
    public async Task SignUp_InvalidFields_Returns400PerField()
    {
        var response = await Client().PostAsJsonAsync(SignUp, new { email = "no-es-un-email", password = "corta", name = "  " }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<ApiErrorResponse>(Ct);
        Assert.Equal(["email", "name", "password"], body!.Errors.Select(e => e.Field).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task SignIn_RightPassword_Returns200WithANewSession()
    {
        var email = NewEmail();
        await SignUpAsync(email, password: "mi-clave-local");

        var response = await Client().PostAsJsonAsync(SignIn, new { email = $" {email.ToUpperInvariant()} ", password = "mi-clave-local" }, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(string.IsNullOrEmpty((await ApiJson.ContentAsync<DevAccessToken>(response)).AccessToken));
        Assert.NotNull(SessionCookie(response));
    }

    [Theory]
    [InlineData("wrong")]
    [InlineData("unknown-email")]
    public async Task SignIn_WrongPasswordOrUnknownEmail_Returns401(string scenario)
    {
        var email = NewEmail();
        await SignUpAsync(email, password: "mi-clave-local");
        var request = scenario == "wrong"
            ? new { email, password = "otra-clave-mala" }
            : new { email = NewEmail(), password = "mi-clave-local" };

        var response = await Client().PostAsJsonAsync(SignIn, request, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Unauthorized, DevAuthErrorCodes.InvalidCredentials);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Session_WithTheCookie_Returns200WithANewToken()
    {
        var cookie = SessionCookie(await PostSignUpAsync(NewEmail()))!;

        var response = await Client(cookie).PostAsync(Session, null, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var token = await ApiJson.ContentAsync<DevAccessToken>(response);
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClientWithToken(token.AccessToken).GetAsync(Me, Ct)).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("unknown-session")]
    public async Task Session_WithoutAValidCookie_Returns401(string? cookie)
    {
        var response = await Client(cookie).PostAsync(Session, null, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Unauthorized, DevAuthErrorCodes.NoSession);
    }

    [Fact]
    public async Task SignOut_EndsTheSessionAndClearsTheCookie()
    {
        var cookie = SessionCookie(await PostSignUpAsync(NewEmail()))!;

        var response = await Client(cookie).PostAsync(SignOut, null, Ct);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains("expires=Thu, 01 Jan 1970", SessionCookieHeader(response), StringComparison.OrdinalIgnoreCase);
        await HttpAssert.ErrorAsync(await Client(cookie).PostAsync(Session, null, Ct), HttpStatusCode.Unauthorized, DevAuthErrorCodes.NoSession);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://evil.example")]
    [InlineData("http://localhost:5080")]
    public async Task Routes_FromAnotherOrigin_Return403(string? origin)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        if (origin is not null)
        {
            client.DefaultRequestHeaders.Add("Origin", origin);
        }

        var response = await client.PostAsJsonAsync(SignIn, new { email = NewEmail(), password = "mi-clave-local" }, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Forbidden, ErrorCodes.OriginNotAllowed);
    }

    [Fact]
    public async Task IdentityAdmin_DeleteUser_RemovesTheIdentityAndItsSessions()
    {
        var email = NewEmail();
        var cookie = SessionCookie(await PostSignUpAsync(email))!;
        var identity = await FindIdentityAsync(email);
        var admin = factory.Services.GetRequiredService<IAuth0ManagementClient>();

        Assert.IsType<DevIdentityAdmin>(admin);
        Assert.True(await admin.SendVerificationEmailAsync(identity.Sub, Ct));
        Assert.True(await admin.SetAdminAsync(identity.Sub, isAdmin: true, Ct));
        Assert.True(await admin.DeleteUserAsync(identity.Sub, Ct));

        Assert.False(await admin.DeleteUserAsync(identity.Sub, Ct));
        Assert.False(await admin.SendVerificationEmailAsync(identity.Sub, Ct));
        await HttpAssert.ErrorAsync(await Client(cookie).PostAsync(Session, null, Ct), HttpStatusCode.Unauthorized, DevAuthErrorCodes.NoSession);
        var signIn = await Client().PostAsJsonAsync(SignIn, new { email, password = "clave-segura-1" }, Ct);
        await HttpAssert.ErrorAsync(signIn, HttpStatusCode.Unauthorized, DevAuthErrorCodes.InvalidCredentials);
    }

    [Fact]
    public async Task SigningKey_IsPersistedAndReloaded()
    {
        var token = await SignUpAsync(NewEmail());
        using var reloaded = new DevSigningKeys(factory.Database, TimeProvider.System);

        await reloaded.SeedAsync(Ct);

        Assert.Equal(1, await factory.Database.GetCollection<DevAuthKeyDocument>("devAuthKeys").CountDocumentsAsync(_ => true, cancellationToken: Ct));
        var kid = new Microsoft.IdentityModel.JsonWebTokens.JsonWebToken(token.AccessToken).Kid;
        Assert.Equal(kid, reloaded.Key.KeyId);
    }

    [Fact]
    public void Startup_LogsOneWarningWithTheActiveSubstitutes()
    {
        _ = factory.Server;

        var warning = Assert.Single(factory.Logs.InCategory(typeof(DevSubstitutesWarning).FullName!));
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains("DevAuth:Enabled=true", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenApi_WithDevAuthEnabled_StillMatchesTheCommittedContract()
    {
        var generated = await factory.CreateClient().GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), Ct);

        Assert.DoesNotContain("/api/dev-auth", generated, StringComparison.Ordinal);
        var committed = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(OpenApiContractTests.ServiceRoot(), "openapi", "v1.json"), Ct));
        Assert.True(JsonNode.DeepEquals(committed, JsonNode.Parse(generated)), "The dev substitutes changed the OpenAPI contract.");
    }

    private static string NewEmail() => $"local-{Guid.NewGuid():N}"[..18] + "@Example.test";

    private HttpClient Client(string? sessionCookie = null)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        client.DefaultRequestHeaders.Add("Origin", DevAuthApiFactory.PublicUrl);
        if (sessionCookie is not null)
        {
            client.DefaultRequestHeaders.Add("Cookie", $"{DevAuthEndpoints.CookieName}={sessionCookie}");
        }

        return client;
    }

    private Task<HttpResponseMessage> PostSignUpAsync(string email, string password = "clave-segura-1", string name = "Socio Local") =>
        Client().PostAsJsonAsync(SignUp, new { email, password, name }, Ct);

    private async Task<DevAccessToken> SignUpAsync(string email, string password = "clave-segura-1", string name = "Socio Local")
    {
        var response = await PostSignUpAsync(email, password, name);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ApiJson.ContentAsync<DevAccessToken>(response);
    }

    private Task<DevIdentityDocument> FindIdentityAsync(string email)
    {
        var key = DevIdentityDocument.EmailKey(email);
        return factory.Database.GetCollection<DevIdentityDocument>("devIdentities").Find(i => i.EmailLower == key).SingleAsync(Ct);
    }

    private static string SessionCookieHeader(HttpResponseMessage response) =>
        Assert.Single(response.Headers.GetValues("Set-Cookie"), h => h.StartsWith(DevAuthEndpoints.CookieName + "=", StringComparison.Ordinal));

    private static string? SessionCookie(HttpResponseMessage response)
    {
        var header = SessionCookieHeader(response);
        var value = header[(DevAuthEndpoints.CookieName.Length + 1)..header.IndexOf(';', StringComparison.Ordinal)];
        return value.Length == 0 ? null : value;
    }
}

public sealed class DevSubstitutesGuardTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Production", "DevAuth:Enabled", "true")]
    [InlineData("N2a", "DevAuth:Enabled", "true")]
    [InlineData("Testing", "DevAuth:Enabled", "true")]
    [InlineData("Production", "MercadoPago:Mode", "Fake")]
    [InlineData("N2a", "MercadoPago:Mode", "fake")]
    [InlineData("Production", "Media:Mode", "Local")]
    [InlineData("N2a", "Media:Mode", "Local")]
    public async Task Startup_SubstituteOutsideDevelopment_Throws(string environment, string key, string value)
    {
        await using var app = new ApiFactory().WithEnvironment(environment).WithSetting(key, value);
        await app.InitializeAsync();

        var exception = Unwrap(Record.Exception(() => app.CreateClient()));

        var guard = Assert.IsType<InvalidOperationException>(exception);
        Assert.Contains(environment, guard.Message, StringComparison.Ordinal);
        Assert.Contains("Development", guard.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("DEPLOYMENT_ENVIRONMENT", "n2a")]
    [InlineData("ORIGIN_SHARED_SECRET", "edge-secret")]
    public async Task Startup_DevelopmentSettingsOnADeployedContainer_Throws(string marker, string value)
    {
        await using var app = new ApiFactory().WithEnvironment("Development").WithSetting(marker, value);
        await app.InitializeAsync();

        var exception = Unwrap(Record.Exception(() => app.CreateClient()));

        var guard = Assert.IsType<InvalidOperationException>(exception);
        Assert.Contains(marker, guard.Message, StringComparison.Ordinal);
        Assert.Contains(DevSubstitutes.DevAuthKey, guard.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Testing")]
    [InlineData("Development")]
    public async Task DevAuthDisabled_MapsNoDevAuthRoutes(string environment)
    {
        await using var app = new ApiFactory().WithEnvironment(environment).WithSetting(DevSubstitutes.DevAuthKey, "false")
            .WithSetting(DevSubstitutes.MercadoPagoModeKey, "Live").WithSetting(DevSubstitutes.MediaModeKey, "Cloudinary");
        await app.InitializeAsync();

        var response = await app.CreateClient().PostAsJsonAsync(new Uri(DevAuthEndpoints.SignInPath, UriKind.Relative), new { }, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        var routes = app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>();
        Assert.DoesNotContain(routes, e => e.RoutePattern.RawText?.Contains("/api/dev", StringComparison.Ordinal) == true);
        Assert.Empty(app.Logs.InCategory(typeof(DevSubstitutesWarning).FullName!));
    }

    [Fact]
    public async Task DevelopmentSettings_EnableTheLocalIdentityProviderWithTheDemoAccounts()
    {
        await using var app = new ApiFactory().WithEnvironment("Development");
        await app.InitializeAsync();

        var devAuth = app.Services.GetRequiredService<IOptions<DevAuthOptions>>().Value;
        var origin = app.Services.GetRequiredService<IOptions<AppOptions>>().Value.Origin;
        var bootstrap = app.Services.GetRequiredService<IOptions<AdminBootstrapOptions>>().Value.Email;

        Assert.Equal((true, "club-local-1234"), (devAuth.Enabled, devAuth.DemoPassword));
        Assert.Equal(("http://localhost:5173", DemoAccounts.Admin.Email), (origin, bootstrap));
        Assert.True(app.Services.GetRequiredService<IOptions<MediaOptions>>().Value.IsLocal);
        Assert.Contains("Media:Mode=Local", Assert.Single(app.Logs.InCategory(typeof(DevSubstitutesWarning).FullName!)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DevAuthEnabled_WithoutPublicUrl_FailsOnStart()
    {
        await using var app = new ApiFactory().WithEnvironment("Development").WithSetting(DevSubstitutes.DevAuthKey, "true")
            .WithSetting("App:PublicUrl", string.Empty);
        await app.InitializeAsync();

        var exception = Unwrap(Record.Exception(() => app.CreateClient()));

        Assert.IsType<OptionsValidationException>(exception);
    }

    private static Exception? Unwrap(Exception? exception) =>
        exception is AggregateException { InnerExceptions.Count: 1 } aggregate ? aggregate.InnerExceptions[0] : exception;
}

/// <summary>The local identity provider's and image storage's routes are the only additions to the anonymous list with the local substitutes.</summary>
public sealed class DevAuthAnonymousEndpointsTests(DevAuthApiFactory factory)
    : AnonymousEndpointsTestsBase(
        factory,
        [.. Api.Infrastructure.Auth.AnonymousEndpoints.All, .. Api.Infrastructure.Auth.AnonymousEndpoints.DevAuth, .. Api.Infrastructure.Auth.AnonymousEndpoints.LocalMedia]),
    IClassFixture<DevAuthApiFactory>;
