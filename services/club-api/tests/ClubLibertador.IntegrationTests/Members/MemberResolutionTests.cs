using System.Net;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.IntegrationTests.Support;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Members;

public sealed class MemberResolutionTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly Uri Me = new("/api/v1/users/me", UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task FirstRequest_CreatesTheMemberWithMemberCreatedInTheOutbox()
    {
        var identity = TestIdentity.NewMember(name: "José Núñez");

        var response = await factory.CreateClientAs(identity).GetAsync(Me, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var member = await factory.FindBySubjectAsync(identity.Subject);
        Assert.True(Guid.TryParse(member.PublicId, out _));
        Assert.Equal(identity.Email, member.Email);
        Assert.Equal(identity.Email, member.EmailLower);
        Assert.Equal(identity.Email, member.EmailExact);
        Assert.True(member.EmailVerified);
        Assert.Equal("José Núñez", member.DisplayName);
        Assert.Equal("jose nunez", member.NameKey);
        Assert.False(member.IsAdmin);
        Assert.Equal(ApiFactory.StartTime.UtcDateTime, member.CreatedAt);
        Assert.Equal(1, await CountMemberCreatedAsync(member.PublicId));
    }

    [Fact]
    public async Task ParallelFirstRequests_CreateExactlyOneMember()
    {
        var identity = TestIdentity.NewMember();
        var clients = Enumerable.Range(0, 8).Select(_ => factory.CreateClientAs(identity)).ToList();

        var responses = await Task.WhenAll(clients.Select(client => client.GetAsync(Me, Ct)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var ids = await Task.WhenAll(responses.Select(r => ApiJson.ContentAsync<MeResponse>(r)));
        Assert.Single(ids.Select(m => m.Id).Distinct());
        Assert.Equal(1, await factory.Members().CountDocumentsAsync(m => m.AuthSubject == identity.Subject, cancellationToken: Ct));
        Assert.Equal(1, await CountMemberCreatedAsync(ids[0].Id));
    }

    [Fact]
    public async Task Tombstone_Returns401AccountDeletedWithoutCreatingAMember()
    {
        var identity = TestIdentity.NewMember();
        await factory.Database.GetCollection<DeletedSubjectDocument>(MembersCollections.DeletedSubjects).InsertOneAsync(
            new DeletedSubjectDocument { AuthSubject = identity.Subject, DeletedAt = factory.Time.GetUtcNow().UtcDateTime },
            cancellationToken: Ct);

        var response = await factory.CreateClientAs(identity).GetAsync(Me, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Unauthorized, AccessCodes.AccountDeleted);
        Assert.Equal(0, await factory.Members().CountDocumentsAsync(m => m.AuthSubject == identity.Subject, cancellationToken: Ct));
    }

    [Fact]
    public async Task DeletionRequested_Returns401AccountDeleted()
    {
        var identity = TestIdentity.NewMember();
        await factory.SeedMemberAsync(m => m.DeletionRequestedAt = factory.Time.GetUtcNow().UtcDateTime, identity);

        var response = await factory.CreateClientAs(identity).GetAsync(Me, Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.Unauthorized, AccessCodes.AccountDeleted);
    }

    [Fact]
    public async Task ChangedClaims_RefreshTheStoredProfile()
    {
        var old = TestIdentity.NewMember(name: "Old Name", emailVerified: false);
        var seeded = await factory.SeedMemberAsync(identity: old);
        var current = old with { Email = "Nuevo.Email@Example.TEST", EmailVerified = true, Name = "Ñandú Pérez" };

        var response = await factory.CreateClientAs(current).GetAsync(Me, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var member = await factory.FindMemberAsync(seeded.PublicId);
        Assert.Equal("Nuevo.Email@Example.TEST", member.Email);
        Assert.Equal("nuevo.email@example.test", member.EmailLower);
        Assert.Equal("nuevo.email@example.test", member.EmailExact);
        Assert.True(member.EmailVerified);
        Assert.Equal("Ñandú Pérez", member.DisplayName);
        Assert.Equal("nandu perez", member.NameKey);
        Assert.Equal(seeded.Version + 1, member.Version);
        Assert.True((await ApiJson.ContentAsync<MeResponse>(response)).EmailVerified);
    }

    [Fact]
    public async Task UnchangedClaims_DoNotWrite()
    {
        var identity = TestIdentity.NewMember();
        var seeded = await factory.SeedMemberAsync(identity: identity);
        var client = factory.CreateClientAs(identity);

        await client.GetAsync(Me, Ct);
        await client.GetAsync(Me, Ct);

        Assert.Equal(seeded.Version, (await factory.FindMemberAsync(seeded.PublicId)).Version);
    }

    [Fact]
    public async Task MissingClaims_KeepTheStoredProfile()
    {
        var identity = TestIdentity.NewMember(name: "Ana");
        var seeded = await factory.SeedMemberAsync(identity: identity);

        await factory.CreateClientAs(new TestIdentity(identity.Subject, Email: null, EmailVerified: null)).GetAsync(Me, Ct);

        var member = await factory.FindMemberAsync(seeded.PublicId);
        Assert.Equal((identity.Email, true, "Ana", seeded.Version), (member.Email, member.EmailVerified, member.DisplayName, member.Version));
    }

    [Fact]
    public async Task NewMemberWithoutNameClaim_UsesTheEmailLocalPart_AndLongNamesAreTruncated()
    {
        var withoutName = TestIdentity.NewMember(name: null);
        var longName = TestIdentity.NewMember(name: new string('a', 80));

        var first = await ApiJson.ContentAsync<MeResponse>(await factory.CreateClientAs(withoutName).GetAsync(Me, Ct));
        var second = await ApiJson.ContentAsync<MeResponse>(await factory.CreateClientAs(longName).GetAsync(Me, Ct));

        Assert.Equal(withoutName.Email![..withoutName.Email!.IndexOf('@', StringComparison.Ordinal)], first.DisplayName);
        Assert.Equal(MemberDocument.DisplayNameMaxLength, second.DisplayName.Length);
    }

    [Fact]
    public async Task ClientSentPlanOrRole_IsIgnored()
    {
        var identity = TestIdentity.NewMember();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/users/me?plan=PREMIUM&isAdmin=true&entitled=true");
        request.Headers.Add("X-Plan", "PREMIUM");
        request.Headers.Add("X-Is-Admin", "true");

        var response = await factory.CreateClientAs(identity).SendAsync(request, Ct);

        var me = await ApiJson.ContentAsync<MeResponse>(response);
        Assert.False(me.Entitled);
        Assert.False(me.IsAdmin);
        Assert.Null(me.Plan);
    }

    private Task<long> CountMemberCreatedAsync(string memberId) =>
        factory.Database.GetCollection<BsonDocument>("outbox").CountDocumentsAsync(
            new BsonDocument { ["type"] = "MemberCreated", ["payload.memberId"] = memberId },
            cancellationToken: Ct);
}
