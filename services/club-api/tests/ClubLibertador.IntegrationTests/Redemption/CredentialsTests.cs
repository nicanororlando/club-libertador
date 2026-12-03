using System.Net;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.Api.Modules.Redemption.Features.Credentials;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.AspNetCore.Routing;
using MongoDB.Bson;
using MongoDB.Driver;
using static ClubLibertador.IntegrationTests.Support.PromotionsData;

namespace ClubLibertador.IntegrationTests.Redemption;

public sealed class CredentialsFactory : ApiFactory;

public sealed class CredentialsTests(CredentialsFactory factory) : IClassFixture<CredentialsFactory>
{
    private static readonly Uri Credential = new(CredentialsEndpoints.Path, UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Issue_EntitledMember_Returns201WithASignedSingleUseCredential()
    {
        var (client, member) = await factory.OwnerAsync(PlanCode.Customer);
        var now = factory.Time.GetUtcNow();

        var response = await client.PostAsync(Credential, null, Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Null(response.Headers.Location);
        HttpAssert.HasSecurityHeaders(response);
        var credential = await ApiJson.ContentAsync<CredentialResponse>(response);
        Assert.StartsWith($"{ApiFactory.AppPublicUrl}/r/v1.", credential.QrUrl.AbsoluteUri, StringComparison.Ordinal);
        Assert.Equal((now.AddSeconds(45), 25, "Socio de Prueba", PlanCode.Customer), (credential.ExpiresAt, credential.RefreshAfterSeconds, credential.MemberDisplayName, credential.Plan));
        Assert.Equal(2, credential.Words.Count);
        var token = Token(credential);
        var decoded = factory.Get<CredentialTokenCodec>().Decode(token, now);
        Assert.Equal(CredentialTokenStatus.Valid, decoded.Status);
        var stored = await Credentials().Find(c => c.PublicId == decoded.CredentialId).SingleAsync(Ct);
        Assert.Equal(
            (member.PublicId, CredentialWords.KeyOf(credential.Words[0], credential.Words[1]), now.ToUnixTimeSeconds() / 30, now.AddSeconds(45).UtcDateTime, (DateTime?)null),
            (stored.MemberId, stored.WordsKey, stored.Window, stored.ExpiresAt, stored.UsedAt));
    }

    [Fact]
    public async Task Issue_Again_GivesANewCredential_AndThePreviousOneStaysValid()
    {
        var (client, _) = await factory.OwnerAsync(PlanCode.Business);
        var first = await IssueAsync(client);

        var second = await IssueAsync(client);

        Assert.NotEqual(first.QrUrl, second.QrUrl);
        var verifier = factory.Get<ICredentialVerifier>();
        Assert.NotNull((await verifier.ConsumeTokenAsync(Token(first), "d-1", Ct)).Credential);
        Assert.NotNull((await verifier.ConsumeTokenAsync(Token(second), "d-1", Ct)).Credential);
    }

    [Fact]
    public async Task Issue_WithoutEntitlement_Returns403_EvenForAnAdmin()
    {
        var (nobody, _) = await factory.OwnerAsync(plan: null);
        var admin = TestIdentity.NewMember(mfa: true);
        await factory.SeedMemberAsync(m => m.IsAdmin = true, admin);
        var unverified = TestIdentity.NewMember(emailVerified: false);
        await factory.SeedMemberAsync(m => m.Subscription = new() { Status = SubscriptionStatus.Active, Plan = PlanCode.Customer }, unverified);

        await HttpAssert.ErrorAsync(await nobody.PostAsync(Credential, null, Ct), HttpStatusCode.Forbidden, AccessCodes.SubscriptionRequired);
        await HttpAssert.ErrorAsync(
            await factory.CreateClientAs(admin).PostAsync(Credential, null, Ct), HttpStatusCode.Forbidden, AccessCodes.SubscriptionRequired);
        await HttpAssert.ErrorAsync(
            await factory.CreateClientAs(unverified).PostAsync(Credential, null, Ct), HttpStatusCode.Forbidden, AccessCodes.EmailNotVerified);
        await HttpAssert.ErrorAsync(await factory.CreateClient().PostAsync(Credential, null, Ct), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task Issue_MoreThan12PerMinute_Returns429()
    {
        var (client, _) = await factory.OwnerAsync(PlanCode.Customer);
        var (other, _) = await factory.OwnerAsync(PlanCode.Customer);
        factory.Time.Advance(TimeSpan.FromSeconds(60 - (factory.Time.GetUtcNow().ToUnixTimeSeconds() % 60)));

        for (var i = 0; i < 12; i++)
        {
            Assert.Equal(HttpStatusCode.Created, (await client.PostAsync(Credential, null, Ct)).StatusCode);
        }

        var limited = await client.PostAsync(Credential, null, Ct);

        await HttpAssert.ErrorAsync(limited, HttpStatusCode.TooManyRequests, ErrorCodes.RateLimited);
        Assert.Equal(TimeSpan.FromSeconds(60), limited.Headers.RetryAfter?.Delta);
        Assert.Equal(HttpStatusCode.Created, (await other.PostAsync(Credential, null, Ct)).StatusCode);
    }

    [Fact]
    public void Route_UsesTheCredentialsRateLimitPolicy()
    {
        _ = factory.Server;
        var endpoint = factory.Get<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().Single(e => e.RoutePattern.RawText == CredentialsEndpoints.Path);

        Assert.Equal(RateLimitPolicies.Credentials, endpoint.Metadata.GetMetadata<RateLimitMetadata>()?.Policy);
    }

    [Fact]
    public async Task Store_WordsAreUniqueAmongUnexpiredCredentials_AndTheIndexCatchesTheRace()
    {
        var repository = factory.Get<ICredentialsRepository>();
        var now = factory.Time.GetUtcNow().UtcDateTime;
        var words = $"manzana {Guid.NewGuid():N}";
        Assert.True(await repository.TryInsertAsync(Stored(words, now), Ct));

        var race = await repository.TryInsertAsync(Stored(words, now), Ct);

        Assert.False(race);
        Assert.True(await repository.ExistsUnexpiredAsync(words, now.AddSeconds(44), Ct));
        Assert.False(await repository.ExistsUnexpiredAsync(words, now.AddSeconds(45), Ct));
        Assert.True(await repository.TryInsertAsync(Stored(words, now.AddSeconds(30)), Ct));
    }

    [Fact]
    public async Task Verifier_Token_IsSingleUse_AndExpiresAfter45Seconds()
    {
        var (client, member) = await factory.OwnerAsync(PlanCode.Customer);
        var verifier = factory.Get<ICredentialVerifier>();
        var credential = await IssueAsync(client);
        var screenshot = await IssueAsync(client);

        var first = await verifier.ConsumeTokenAsync(Token(credential), "d-1", Ct);
        var again = await verifier.ConsumeTokenAsync(Token(credential), "d-2", Ct);
        factory.Time.Advance(TimeSpan.FromSeconds(45));
        var late = await verifier.ConsumeTokenAsync(Token(screenshot), "d-1", Ct);
        var forged = await verifier.ConsumeTokenAsync(Forged(Token(credential)), "d-1", Ct);

        Assert.Equal(member.PublicId, first.Credential?.MemberId);
        Assert.Equal((CredentialFailure.Used, CredentialFailure.Expired, CredentialFailure.Invalid), (again.Failure, late.Failure, forged.Failure));
        var stored = await Credentials().Find(c => c.PublicId == first.Credential!.CredentialId).SingleAsync(Ct);
        Assert.Equal("d-1", stored.UsedByDeviceId);
    }

    [Fact]
    public async Task Verifier_ParallelScansOfOneQr_ConsumeItOnce()
    {
        var (client, _) = await factory.OwnerAsync(PlanCode.Customer);
        var token = Token(await IssueAsync(client));
        var verifier = factory.Get<ICredentialVerifier>();

        var checks = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => verifier.ConsumeTokenAsync(token, $"d-{i}", Ct)));

        Assert.Single(checks, c => c.Credential is not null);
        Assert.All(checks.Where(c => c.Credential is null), c => Assert.Equal(CredentialFailure.Used, c.Failure));
    }

    [Fact]
    public async Task Verifier_Words_MatchWithoutAccentsOrCase_AndTwoMatchesAreAmbiguous()
    {
        var (client, member) = await factory.OwnerAsync(PlanCode.Customer);
        var verifier = factory.Get<ICredentialVerifier>();
        var credential = await IssueAsync(client);
        var now = factory.Time.GetUtcNow().UtcDateTime;
        var shared = $"pera {Guid.NewGuid():N}";
        await factory.Get<ICredentialsRepository>().TryInsertAsync(Stored(shared, now.AddSeconds(-30)), Ct);
        await factory.Get<ICredentialsRepository>().TryInsertAsync(Stored(shared, now), Ct);

        var typed = await verifier.ConsumeWordsAsync(credential.Words[0].ToUpperInvariant(), $" {SearchKey.Normalize(credential.Words[1])} ", "d-1", Ct);
        var ambiguous = await verifier.ConsumeWordsAsync("pera", shared["pera ".Length..], "d-1", Ct);
        var unknown = await verifier.ConsumeWordsAsync("pera", Guid.NewGuid().ToString("N"), "d-1", Ct);
        var reused = await verifier.ConsumeWordsAsync(credential.Words[0], credential.Words[1], "d-1", Ct);

        Assert.Equal(member.PublicId, typed.Credential?.MemberId);
        Assert.Equal((CredentialFailure.Ambiguous, CredentialFailure.Invalid, CredentialFailure.Used), (ambiguous.Failure, unknown.Failure, reused.Failure));
    }

    [Fact]
    public async Task PersonalData_NothingToExport_AndErasingDeletesTheCredentials()
    {
        var (client, member) = await factory.OwnerAsync(PlanCode.Customer);
        await IssueAsync(client);
        var source = factory.Get<IEnumerable<IPersonalDataSource>>().Single(s => s.Name == "redemption");

        Assert.Null(await source.ExportAsync(member.PublicId, Ct));
        await source.EraseAsync(member.PublicId, Ct);

        Assert.False(await Credentials().Find(c => c.MemberId == member.PublicId).AnyAsync(Ct));
    }

    [Fact]
    public async Task Indexes_ExistOnCredentials_WithATenMinuteTtl()
    {
        _ = factory.Server;
        var indexes = await (await factory.Database.GetCollection<BsonDocument>(CredentialsIndexes.Collection).Indexes.ListAsync(Ct)).ToListAsync(Ct);

        Assert.Superset(
            new HashSet<string> { "publicId_unique", CredentialsIndexes.WordsWindow, CredentialsIndexes.WordsExpiry, "memberId", CredentialsIndexes.Ttl },
            new HashSet<string>(indexes.Select(i => i["name"].AsString)));
        Assert.True(indexes.Single(i => i["name"] == CredentialsIndexes.WordsWindow)["unique"].AsBoolean);
        Assert.Equal(600, indexes.Single(i => i["name"] == CredentialsIndexes.Ttl)["expireAfterSeconds"].ToInt32());
    }

    private static string Token(CredentialResponse credential) => credential.QrUrl.AbsolutePath["/r/".Length..];

    private static string Forged(string token)
    {
        var signature = token.LastIndexOf('.') + 1;
        return token[..signature] + (token[signature] == 'A' ? 'B' : 'A') + token[(signature + 1)..];
    }

    private static async Task<CredentialResponse> IssueAsync(HttpClient client)
    {
        var response = await client.PostAsync(Credential, null, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ApiJson.ContentAsync<CredentialResponse>(response);
    }

    private static CredentialDocument Stored(string wordsKey, DateTime issuedAt) => new()
    {
        PublicId = CredentialTokenCodec.NewCredentialId(),
        MemberId = "m-other",
        WordsKey = wordsKey,
        Window = new DateTimeOffset(issuedAt).ToUnixTimeSeconds() / 30,
        IssuedAt = issuedAt,
        ExpiresAt = issuedAt.AddSeconds(45),
    };

    private IMongoCollection<CredentialDocument> Credentials() => factory.Database.GetCollection<CredentialDocument>(CredentialsIndexes.Collection);
}

/// <summary>Development without <c>CREDENTIAL_SIGNING_KEY</c>: a local key is generated once and shared by every instance on the database.</summary>
public sealed class DevelopmentCredentialKeyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Development_WithoutAKey_GeneratesAndPersistsOne()
    {
        await using var first = new ApiFactory().WithEnvironment("Development").WithSetting("Credentials:SigningKey", string.Empty);
        await first.InitializeAsync();
        _ = first.Server;
        await using var second = ApiFactory.SharingDatabase(first.DatabaseName)
            .WithEnvironment("Development").WithSetting("Credentials:SigningKey", string.Empty);
        await second.InitializeAsync();
        _ = second.Server;

        var token = first.Get<CredentialTokenCodec>().Encode(CredentialTokenCodec.NewCredentialId(), DateTimeOffset.UtcNow.AddMinutes(1));

        Assert.Equal(CredentialTokenStatus.Valid, second.Get<CredentialTokenCodec>().Decode(token, DateTimeOffset.UtcNow).Status);
        Assert.Equal(1, await first.Database.GetCollection<BsonDocument>(CredentialSigningKeys.DevKeysCollection).CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty, cancellationToken: Ct));
        Assert.Contains(first.Logs.Entries, e => e.Message.Contains("CREDENTIAL_SIGNING_KEY is not set", StringComparison.Ordinal));
    }
}
