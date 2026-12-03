using System.Net;
using System.Text.Json.Nodes;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.IntegrationTests.Support;
using MongoDB.Bson;
using MongoDB.Driver;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace ClubLibertador.IntegrationTests.Members;

public sealed class MeEndpointsTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly Uri Me = new("/api/v1/users/me", UriKind.Relative);
    private static readonly Uri VerificationEmail = new("/api/v1/users/me/verification-email", UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetMe_NewMember_Returns200WithTheMemberNotEntitled()
    {
        var identity = TestIdentity.NewMember(name: "Ana Gómez");

        var response = await factory.CreateClientAs(identity).GetAsync(Me, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var envelope = await ApiJson.EnvelopeAsync<MeResponse>(response);
        Assert.Equal(1, envelope.Metadata.ContentItemCount);
        var me = envelope.Content;
        Assert.Equal((identity.Email, true, "Ana Gómez"), (me.Email, me.EmailVerified, me.DisplayName));
        Assert.False(me.Entitled);
        Assert.False(me.IsAdmin);
        Assert.True(me.TrialAvailable);
        Assert.Null(me.Plan);
        Assert.Null(me.Subscription);
        Assert.Null(me.Complimentary);
    }

    [Fact]
    public async Task GetMe_NewMember_WritesAbsentStateAsNull()
    {
        var response = await factory.CreateClientAs(TestIdentity.NewMember()).GetAsync(Me, Ct);

        var content = JsonNode.Parse(await response.Content.ReadAsStringAsync(Ct))!["content"]!.AsObject();
        foreach (var field in new[] { "plan", "subscription", "complimentary" })
        {
            Assert.True(content.ContainsKey(field), $"'{field}' is missing");
            Assert.Null(content[field]);
        }
    }

    [Fact]
    public async Task GetMe_UnverifiedEmail_Returns200()
    {
        var response = await factory.CreateClientAs(TestIdentity.NewMember(emailVerified: false)).GetAsync(Me, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False((await ApiJson.ContentAsync<MeResponse>(response)).EmailVerified);
    }

    [Fact]
    public async Task GetMe_Anonymous_Returns401()
    {
        var response = await factory.CreateClient().GetAsync(Me, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task GetMe_WithSubscriptionAndComplimentary_ReturnsStateAndPaidPlan()
    {
        var identity = TestIdentity.NewMember();
        var now = factory.Time.GetUtcNow();
        await factory.SeedMemberAsync(
            m =>
            {
                m.TrialUsed = true;
                m.Subscription = new SubscriptionState
                {
                    Status = SubscriptionStatus.PastDue,
                    Plan = PlanCode.Business,
                    PaidThrough = now.AddDays(5).UtcDateTime,
                };
                m.Complimentary = new ComplimentaryAccess { Plan = PlanCode.Premium, Until = now.AddDays(30).UtcDateTime, GrantedBy = "a" };
            },
            identity);

        var me = await ApiJson.ContentAsync<MeResponse>(await factory.CreateClientAs(identity).GetAsync(Me, Ct));

        Assert.True(me.Entitled);
        Assert.Equal(PlanCode.Business, me.Plan);
        Assert.False(me.TrialAvailable);
        Assert.Equal(SubscriptionStatus.PastDue, me.Subscription!.Status);
        Assert.Equal(now.AddDays(5), me.Subscription.PaidThrough);
        Assert.Equal(new MeComplimentary(PlanCode.Premium, now.AddDays(30)), me.Complimentary);
    }

    [Fact]
    public async Task GetMe_StoresEnumsInUpperSnakeCase()
    {
        var identity = TestIdentity.NewMember();
        var member = await factory.SeedMemberAsync(
            m => m.Subscription = new SubscriptionState { Status = SubscriptionStatus.PastDue, Plan = PlanCode.Premium },
            identity);

        var stored = await factory.Database.GetCollection<BsonDocument>(MembersCollections.Members)
            .Find(new BsonDocument("publicId", member.PublicId)).SingleAsync(Ct);

        Assert.Equal("PAST_DUE", stored["subscription"]["status"].AsString);
        Assert.Equal("PREMIUM", stored["subscription"]["plan"].AsString);
    }

    [Fact]
    public async Task VerificationEmail_Unverified_Returns202AndAsksAuth0()
    {
        var identity = TestIdentity.NewMember(emailVerified: false);

        var response = await factory.CreateClientAs(identity).PostAsync(VerificationEmail, null, Ct);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        await factory.Auth0.Received(1).SendVerificationEmailAsync(identity.Subject, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task VerificationEmail_AlreadyVerified_Returns409()
    {
        var response = await factory.CreateClientAs(TestIdentity.NewMember()).PostAsync(VerificationEmail, null, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Conflict, MembersErrorCodes.EmailAlreadyVerified);
    }

    [Fact]
    public async Task VerificationEmail_SecondWithinAMinute_Returns429()
    {
        var client = factory.CreateClientAs(TestIdentity.NewMember(emailVerified: false));

        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsync(VerificationEmail, null, Ct)).StatusCode);
        var second = await client.PostAsync(VerificationEmail, null, Ct);

        await HttpAssert.ErrorAsync(second, HttpStatusCode.TooManyRequests, ErrorCodes.RateLimited);
        Assert.NotNull(second.Headers.RetryAfter);
    }

    [Fact]
    public async Task VerificationEmail_Auth0Unavailable_Returns503()
    {
        var identity = TestIdentity.NewMember(emailVerified: false);
        factory.Auth0.SendVerificationEmailAsync(identity.Subject, Arg.Any<CancellationToken>())
            .ThrowsAsync(new DependencyUnavailableException(Auth0ManagementRegistration.ErrorCode));

        var response = await factory.CreateClientAs(identity).PostAsync(VerificationEmail, null, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.ServiceUnavailable, Auth0ManagementRegistration.ErrorCode);
    }

    [Fact]
    public async Task VerificationEmail_UserMissingInAuth0_Returns503()
    {
        var identity = TestIdentity.NewMember(emailVerified: false);
        factory.Auth0.SendVerificationEmailAsync(identity.Subject, Arg.Any<CancellationToken>()).Returns(false);

        var response = await factory.CreateClientAs(identity).PostAsync(VerificationEmail, null, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.ServiceUnavailable, Auth0ManagementRegistration.ErrorCode);
    }

    [Fact]
    public async Task VerificationEmail_Anonymous_Returns401()
    {
        var response = await factory.CreateClient().PostAsync(VerificationEmail, null, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }
}

public sealed class MeRequestCostTests(ProbedMembersFactory factory) : IClassFixture<ProbedMembersFactory>
{
    private static readonly Uri Me = new("/api/v1/users/me", UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetMe_ReusesTheMemberResolvedForTheRequest_WithTheRefreshedClaims()
    {
        var old = TestIdentity.NewMember(name: "Nombre Viejo", emailVerified: false);
        var seeded = await factory.SeedMemberAsync(m => m.TrialUsed = true, old);
        var current = old with { Email = "Cambiado@Example.TEST", EmailVerified = true, Name = "Nombre Nuevo" };

        var me = await ApiJson.ContentAsync<MeResponse>(await factory.CreateClientAs(current).GetAsync(Me, Ct));

        Assert.Equal(
            (seeded.PublicId, "Cambiado@Example.TEST", true, "Nombre Nuevo", false),
            (me.Id, me.Email, me.EmailVerified, me.DisplayName, me.TrialAvailable));
        Assert.Equal(0, factory.Probe.FindByIdCalls(seeded.PublicId));
    }

    [Fact]
    public async Task Resolution_ReadsOnlyTheAccessFields()
    {
        var identity = TestIdentity.NewMember();
        var seeded = await factory.SeedMemberAsync(identity: identity);

        Assert.Equal(HttpStatusCode.OK, (await factory.CreateClientAs(identity).GetAsync(Me, Ct)).StatusCode);

        var read = factory.Probe.LastAccessRead(identity.Subject);
        Assert.NotNull(read);
        Assert.Equal(seeded.PublicId, read.PublicId);
        Assert.Equal((string.Empty, string.Empty, 0L, default(DateTime)), (read.AuthSubject, read.EmailLower, read.Version, read.CreatedAt));
        Assert.Null(read.NameKey);
    }
}
