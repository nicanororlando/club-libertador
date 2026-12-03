using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.Api.Modules.Redemption.Features.Credentials;
using ClubLibertador.Api.Modules.Redemption.Features.Devices;
using ClubLibertador.Api.Modules.Redemption.Features.Redemptions;
using ClubLibertador.Api.Modules.Redemption.Public;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.AspNetCore.Routing;
using MongoDB.Bson;
using MongoDB.Driver;
using static ClubLibertador.IntegrationTests.Support.RedemptionData;

namespace ClubLibertador.IntegrationTests.Redemption;

/// <summary>Redemptions with high pairing limits (pairing is tested in <see cref="DevicesTests"/>) and the outbox dispatched by the tests.</summary>
public sealed class RedemptionsFactory : ApiFactory
{
    public RedemptionsFactory() => WithSetting("RateLimiting:Policies:sensitive:PermitLimit", "1000")
        .WithSetting($"RateLimiting:Policies:{RateLimitPolicies.DevicePairingCodes}:PermitLimit", "1000")
        .WithoutHostedService<OutboxBackgroundService>();
}

public sealed class RedemptionsTests(RedemptionsFactory factory) : IClassFixture<RedemptionsFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Redeem_Token_Returns201Green_AndRecordsTheRedemptionWithSnapshots()
    {
        var shop = await factory.ShopAsync("Panadería La Esquina");
        var device = await factory.PairAsync(shop.Client);
        var (member, memberDocument) = await factory.MemberAsync("Ana Gómez");
        var credential = await CredentialAsync(member);

        var response = await device.RedeemAsync(credential);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Null(response.Headers.Location);
        HttpAssert.HasSecurityHeaders(response);
        var result = await ApiJson.ContentAsync<RedemptionResult>(response);
        Assert.Equal(("Ana Gómez", "20% de descuento", RedemptionMethod.Qr, factory.Time.GetUtcNow()), (result.MemberDisplayName, result.PromotionTitle, result.Method, result.RedeemedAt));
        var stored = await factory.RedemptionRecords().Find(r => r.PublicId == result.Id).SingleAsync(Ct);
        Assert.Equal(
            (shop.Business.Id, "Panadería La Esquina", shop.PromotionId, "20% de descuento", memberDocument.PublicId, "Ana Gómez", device.DeviceId),
            (stored.BusinessId, stored.BusinessName, stored.PromotionId, stored.PromotionTitle, stored.MemberId, stored.MemberDisplayName, stored.DeviceId));
        Assert.Equal(1, await factory.Database.GetCollection<BsonDocument>("outbox").CountDocumentsAsync(
            new BsonDocument { ["type"] = nameof(RedemptionRecorded), ["payload.redemptionId"] = result.Id },
            cancellationToken: Ct));
    }

    [Fact]
    public async Task Redeem_SameQrAgain_Returns422Used_ExpiredOne422Expired_ForgedOne422Invalid()
    {
        var shop = await factory.ShopAsync();
        var device = await factory.PairAsync(shop.Client);
        var (member, _) = await factory.MemberAsync();
        var used = await CredentialAsync(member);
        var late = await CredentialAsync(member);
        Assert.Equal(HttpStatusCode.Created, (await device.RedeemAsync(used)).StatusCode);

        var again = await device.RedeemAsync(used);
        factory.Time.Advance(TimeSpan.FromSeconds(45));
        var expired = await device.RedeemAsync(late);
        var forged = await device.Client.PostAsJsonAsync(Redemptions, new { token = "v1.not-a-token" }, Ct);

        await AssertRedAsync(again, HttpStatusCode.UnprocessableEntity, RedemptionErrorCodes.CredentialUsed);
        await AssertRedAsync(expired, HttpStatusCode.UnprocessableEntity, RedemptionErrorCodes.CredentialExpired);
        await AssertRedAsync(forged, HttpStatusCode.UnprocessableEntity, RedemptionErrorCodes.CredentialInvalid);
    }

    [Fact]
    public async Task Redeem_InactiveMembership_Returns422_AndTheCredentialStaysUsed()
    {
        var shop = await factory.ShopAsync();
        var device = await factory.PairAsync(shop.Client);
        var (member, memberDocument) = await factory.MemberAsync();
        var credential = await CredentialAsync(member);
        await factory.Members().UpdateOneAsync(
            m => m.PublicId == memberDocument.PublicId, Builders<MemberDocument>.Update.Set(m => m.Subscription, null), cancellationToken: Ct);

        var inactive = await device.RedeemAsync(credential);
        await factory.Members().UpdateOneAsync(
            m => m.PublicId == memberDocument.PublicId,
            Builders<MemberDocument>.Update.Set(m => m.Subscription, new SubscriptionState { Status = SubscriptionStatus.Active, Plan = PlanCode.Customer }),
            cancellationToken: Ct);
        var retried = await device.RedeemAsync(credential);

        await AssertRedAsync(inactive, HttpStatusCode.UnprocessableEntity, RedemptionErrorCodes.MembershipInactive);
        await AssertRedAsync(retried, HttpStatusCode.UnprocessableEntity, RedemptionErrorCodes.CredentialUsed);
        Assert.False(await factory.RedemptionRecords().Find(r => r.MemberId == memberDocument.PublicId).AnyAsync(Ct));
    }

    [Fact]
    public async Task Redeem_BusinessWithoutVisiblePromotion_Returns422NoActivePromotion()
    {
        var (owner, _, _) = await factory.OwnerWithBusinessAsync();
        var device = await factory.PairAsync(owner);
        var (member, _) = await factory.MemberAsync();

        await AssertRedAsync(await device.RedeemAsync(await CredentialAsync(member)), HttpStatusCode.UnprocessableEntity, RedemptionErrorCodes.NoActivePromotion);
    }

    [Fact]
    public async Task Redeem_UnpairedPhone_Returns401WithoutMemberData_AndRecordsNothing()
    {
        var (member, memberDocument) = await factory.MemberAsync("Nombre Privado");
        var credential = await CredentialAsync(member);

        var unpaired = await factory.CreateCounterClient().PostAsJsonAsync(Redemptions, new { token = Token(credential) }, Ct);
        var forgedCookie = await factory.CreateCounterClient("forged").PostAsJsonAsync(Redemptions, new { token = Token(credential) }, Ct);

        await HttpAssert.ErrorAsync(unpaired, HttpStatusCode.Unauthorized, CounterDeviceAuth.NotPaired);
        await HttpAssert.ErrorAsync(forgedCookie, HttpStatusCode.Unauthorized, CounterDeviceAuth.NotPaired);
        Assert.DoesNotContain("Nombre Privado", await unpaired.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        var stored = await factory.Database.GetCollection<CredentialDocument>(CredentialsIndexes.Collection)
            .Find(c => c.MemberId == memberDocument.PublicId).SingleAsync(Ct);
        Assert.Null(stored.UsedAt);
        Assert.False(await factory.RedemptionRecords().Find(r => r.MemberId == memberDocument.PublicId).AnyAsync(Ct));
    }

    [Fact]
    public async Task Redeem_WithoutOrigin_Returns403_HiddenBusiness403_InvalidBody400()
    {
        var shop = await factory.ShopAsync();
        var device = await factory.PairAsync(shop.Client);
        var (member, _) = await factory.MemberAsync();
        var credential = await CredentialAsync(member);

        var crossSite = await factory.CreateCounterClient(device.Cookie, withOrigin: false).PostAsJsonAsync(Redemptions, new { token = Token(credential) }, Ct);
        var both = await device.Client.PostAsJsonAsync(Redemptions, new { token = Token(credential), words = credential.Words }, Ct);
        var neither = await device.Client.PostAsJsonAsync(Redemptions, new { }, Ct);
        var oneWord = await device.RedeemWordsAsync("manzana");
        await factory.SuspendAsync(shop.Business.Id);
        var hidden = await device.RedeemAsync(credential);

        await HttpAssert.ErrorAsync(crossSite, HttpStatusCode.Forbidden, ErrorCodes.OriginNotAllowed);
        Assert.Equal("token", (await HttpAssert.ErrorAsync(both, HttpStatusCode.BadRequest, ErrorCodes.InvalidField)).Errors[0].Field);
        await HttpAssert.ErrorAsync(neither, HttpStatusCode.BadRequest, ErrorCodes.InvalidField);
        Assert.Equal("words", (await HttpAssert.ErrorAsync(oneWord, HttpStatusCode.BadRequest, ErrorCodes.InvalidField)).Errors[0].Field);
        await HttpAssert.ErrorAsync(hidden, HttpStatusCode.Forbidden, CounterDeviceAuth.BusinessNotVisible);
    }

    [Fact]
    public async Task Redeem_ParallelScansOfOneQr_OnlyOneIsGreen()
    {
        var shop = await factory.ShopAsync();
        var devices = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => factory.PairAsync(shop.Client, $"Caja {i}")));
        var (member, _) = await factory.MemberAsync();
        var credential = await CredentialAsync(member);

        var responses = await Task.WhenAll(devices.Select(d => d.RedeemAsync(credential)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        foreach (var red in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
        {
            await HttpAssert.ErrorAsync(red, HttpStatusCode.UnprocessableEntity, RedemptionErrorCodes.CredentialUsed);
        }
    }

    [Fact]
    public async Task Redeem_Words_Returns201_IgnoringCaseAndAccents()
    {
        var shop = await factory.ShopAsync();
        var device = await factory.PairAsync(shop.Client);
        var (member, _) = await factory.MemberAsync("Luis");
        var credential = await CredentialAsync(member);

        var response = await device.RedeemWordsAsync(credential.Words[0].ToUpperInvariant(), $" {SearchKey.Normalize(credential.Words[1])} ");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var result = await ApiJson.ContentAsync<RedemptionResult>(response);
        Assert.Equal(("Luis", RedemptionMethod.Words), (result.MemberDisplayName, result.Method));
    }

    [Fact]
    public async Task Redeem_WordsMatchingTwoCredentials_Returns409Ambiguous()
    {
        var shop = await factory.ShopAsync();
        var device = await factory.PairAsync(shop.Client);
        var now = factory.Time.GetUtcNow().UtcDateTime;
        var adjective = Guid.NewGuid().ToString("N");
        var repository = factory.Get<ICredentialsRepository>();
        await repository.TryInsertAsync(Stored($"pera {adjective}", now.AddSeconds(-30)), Ct);
        await repository.TryInsertAsync(Stored($"pera {adjective}", now), Ct);

        await AssertRedAsync(await device.RedeemWordsAsync("pera", adjective), HttpStatusCode.Conflict, RedemptionErrorCodes.AmbiguousCode);
    }

    [Fact]
    public async Task Redeem_FiveWrongWordsOnADevice_LocksItsWordsFor10Minutes_QrStillWorks()
    {
        var shop = await factory.ShopAsync();
        var device = await factory.PairAsync(shop.Client, "Caja 1");
        var sibling = await factory.PairAsync(shop.Client, "Caja 2");
        var (member, _) = await factory.MemberAsync();
        AlignToTenMinuteWindow();
        for (var i = 0; i < 5; i++)
        {
            await AssertRedAsync(await device.RedeemWordsAsync("pera", $"nada{i}"), HttpStatusCode.UnprocessableEntity, RedemptionErrorCodes.CredentialInvalid);
        }

        var words = await CredentialAsync(member);
        var locked = await device.RedeemWordsAsync(words.Words[0], words.Words[1]);
        var qr = await device.RedeemAsync(await CredentialAsync(member));
        var siblingWords = await sibling.RedeemWordsAsync(words.Words[0], words.Words[1]);
        factory.Time.Advance(TimeSpan.FromMinutes(10));
        var unlocked = await device.RedeemWordsAsync("pera", "nada");

        await HttpAssert.ErrorAsync(locked, HttpStatusCode.TooManyRequests, RedemptionErrorCodes.DeviceLocked);
        Assert.Equal(TimeSpan.FromMinutes(10), locked.Headers.RetryAfter?.Delta);
        Assert.Equal(HttpStatusCode.Created, qr.StatusCode);
        Assert.Equal(HttpStatusCode.Created, siblingWords.StatusCode);
        await AssertRedAsync(unlocked, HttpStatusCode.UnprocessableEntity, RedemptionErrorCodes.CredentialInvalid);
    }

    [Fact]
    public async Task Redeem_TwentyWrongWordsAcrossTheBusiness_LocksItsWords()
    {
        var shop = await factory.ShopAsync();
        var devices = new List<PairedDevice>();
        for (var i = 0; i < 6; i++)
        {
            devices.Add(await factory.PairAsync(shop.Client, $"Caja {i}"));
        }

        AlignToTenMinuteWindow();
        for (var i = 0; i < 20; i++)
        {
            await AssertRedAsync(await devices[i % 5].RedeemWordsAsync("pera", $"nada{i}"), HttpStatusCode.UnprocessableEntity, RedemptionErrorCodes.CredentialInvalid);
        }

        await HttpAssert.ErrorAsync(await devices[5].RedeemWordsAsync("pera", "nada"), HttpStatusCode.TooManyRequests, RedemptionErrorCodes.DeviceLocked);
    }

    [Fact]
    public async Task Redeem_ParallelWrongWordsOnADevice_EvaluatesFive_AndTheRestAreLocked()
    {
        var shop = await factory.ShopAsync();
        var device = await factory.PairAsync(shop.Client);
        AlignToTenMinuteWindow();

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => device.RedeemWordsAsync("pera", $"nada{i}")));

        await AssertEvaluatedAsync(responses, evaluated: 5);
    }

    [Fact]
    public async Task Redeem_ParallelWrongWordsAcrossTheBusiness_EvaluatesTwenty_AndTheRestAreLocked()
    {
        var shop = await factory.ShopAsync();
        var devices = new List<PairedDevice>();
        for (var i = 0; i < 5; i++)
        {
            devices.Add(await factory.PairAsync(shop.Client, $"Caja {i}"));
        }

        AlignToTenMinuteWindow();

        var responses = await Task.WhenAll(Enumerable.Range(0, 25).Select(i => devices[i % 5].RedeemWordsAsync("pera", $"nada{i}")));

        await AssertEvaluatedAsync(responses, evaluated: 20);
    }

    [Fact]
    public async Task Redeem_CorrectWords_DoNotCountTowardsTheLockout()
    {
        var shop = await factory.ShopAsync();
        var device = await factory.PairAsync(shop.Client);
        AlignToTenMinuteWindow();
        for (var i = 0; i < 4; i++)
        {
            await AssertRedAsync(await device.RedeemWordsAsync("pera", $"nada{i}"), HttpStatusCode.UnprocessableEntity, RedemptionErrorCodes.CredentialInvalid);
        }

        for (var i = 0; i < 3; i++)
        {
            var words = (await CredentialAsync((await factory.MemberAsync()).Client)).Words;
            Assert.Equal(HttpStatusCode.Created, (await device.RedeemWordsAsync(words[0], words[1])).StatusCode);
        }

        await AssertRedAsync(await device.RedeemWordsAsync("pera", "nada4"), HttpStatusCode.UnprocessableEntity, RedemptionErrorCodes.CredentialInvalid);
        await HttpAssert.ErrorAsync(await device.RedeemWordsAsync("pera", "nada5"), HttpStatusCode.TooManyRequests, RedemptionErrorCodes.DeviceLocked);
    }

    [Fact]
    public async Task Redeem_MoreThan30PerMinuteOnADevice_Returns429()
    {
        var shop = await factory.ShopAsync();
        var device = await factory.PairAsync(shop.Client);
        factory.Time.Advance(TimeSpan.FromSeconds(60 - (factory.Time.GetUtcNow().ToUnixTimeSeconds() % 60)));
        for (var i = 0; i < 30; i++)
        {
            await device.Client.PostAsJsonAsync(Redemptions, new { token = "v1.x" }, Ct);
        }

        await HttpAssert.ErrorAsync(
            await device.Client.PostAsJsonAsync(Redemptions, new { token = "v1.x" }, Ct), HttpStatusCode.TooManyRequests, ErrorCodes.RateLimited);
    }

    [Fact]
    public void Route_UsesTheRedemptionsRateLimitPolicy()
    {
        _ = factory.Server;
        var endpoint = factory.Get<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().Single(e => e.RoutePattern.RawText == RedemptionsEndpoints.Path);

        Assert.Equal(RateLimitPolicies.Redemptions, endpoint.Metadata.GetMetadata<RateLimitMetadata>()?.Policy);
    }

    [Fact]
    public async Task PersonalData_ExportsRedemptionsAndPairedDevices_EraseAnonymizesAndRevokes()
    {
        var shop = await factory.ShopAsync("Librería Horizonte");
        var device = await factory.PairAsync(shop.Client, "Caja");
        var (member, memberDocument) = await factory.MemberAsync("Eva");
        Assert.Equal(HttpStatusCode.Created, (await device.RedeemAsync(await CredentialAsync(member))).StatusCode);
        var source = factory.Get<IEnumerable<IPersonalDataSource>>().Single(s => s.Name == "redemption");

        var memberExport = Assert.IsType<RedemptionDataExport>(await source.ExportAsync(memberDocument.PublicId, Ct));
        var ownerExport = Assert.IsType<RedemptionDataExport>(await source.ExportAsync(shop.Member.PublicId, Ct));
        await source.EraseAsync(memberDocument.PublicId, Ct);
        await source.EraseAsync(shop.Member.PublicId, Ct);

        Assert.Equal(("Librería Horizonte", "20% de descuento"), (memberExport.Redemptions[0].BusinessName, memberExport.Redemptions[0].PromotionTitle));
        Assert.Empty(memberExport.Devices);
        Assert.Equal("Caja", Assert.Single(ownerExport.Devices).Name);
        var anonymized = await factory.RedemptionRecords().Find(r => r.BusinessId == shop.Business.Id).SingleAsync(Ct);
        Assert.Equal((RedemptionDocument.Anonymized, RedemptionDocument.Anonymized), (anonymized.MemberId, anonymized.MemberDisplayName));
        Assert.Null(await source.ExportAsync(memberDocument.PublicId, Ct));
        await HttpAssert.ErrorAsync(await device.Client.GetAsync(CurrentDevice, Ct), HttpStatusCode.Unauthorized, CounterDeviceAuth.NotPaired);
    }

    [Fact]
    public async Task Indexes_ExistOnRedemptionsAndClaims()
    {
        _ = factory.Server;
        var redemptions = await IndexesAsync(RedemptionCollections.Redemptions);
        var claims = await IndexesAsync(RedemptionCollections.Claims);

        Assert.True(redemptions["credentialId_unique"]["unique"].AsBoolean);
        Assert.True(redemptions["publicId_unique"]["unique"].AsBoolean);
        Assert.Superset(
            new HashSet<string> { RedemptionsIndexes.ByDate, RedemptionsIndexes.ByBusiness, RedemptionsIndexes.ByPromotion, RedemptionsIndexes.ByMember },
            new HashSet<string>(redemptions.Keys));
        Assert.Equal(0, claims[RedemptionsIndexes.ClaimsTtl]["expireAfterSeconds"].ToInt32());
    }

    /// <summary>
    /// Measures the verify route in-process (the SLO is p95 &lt; 300 ms): sequential token redemptions, each a fresh credential, over four
    /// devices. Wall-clock, so explicit only: <c>dotnet test --filter Redeem_Latency -- xUnit.Explicit=only</c>.
    /// </summary>
    [Fact(Explicit = true)]
    public async Task Redeem_Latency_P95IsUnder300Milliseconds()
    {
        var shop = await factory.ShopAsync();
        var devices = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => factory.PairAsync(shop.Client, $"Caja {i}")));
        var credentials = new List<CredentialResponse>();
        for (var i = 0; i <= 100; i++)
        {
            credentials.Add(await CredentialAsync((await factory.MemberAsync()).Client));
        }

        await devices[0].RedeemAsync(credentials[^1]);
        credentials.RemoveAt(credentials.Count - 1);
        var durations = new List<double>();
        for (var i = 0; i < credentials.Count; i++)
        {
            var started = Stopwatch.GetTimestamp();
            var response = await devices[i % devices.Length].RedeemAsync(credentials[i]);
            durations.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        durations.Sort();
        var p95 = durations[(int)Math.Ceiling(durations.Count * 0.95) - 1];
        TestContext.Current.SendDiagnosticMessage($"Redeem latency p50={durations[durations.Count / 2]:F1} ms p95={p95:F1} ms");
        Assert.True(p95 < 300, $"p95 {p95:F1} ms");
    }

    private void AlignToTenMinuteWindow()
    {
        var seconds = factory.Time.GetUtcNow().ToUnixTimeSeconds() % 600;
        factory.Time.Advance(TimeSpan.FromSeconds(600 - seconds));
    }

    /// <summary>Exactly <paramref name="evaluated"/> wrong-word attempts were looked up (422); every other one was refused (429).</summary>
    private static async Task AssertEvaluatedAsync(HttpResponseMessage[] responses, int evaluated)
    {
        Assert.Equal(evaluated, responses.Count(r => r.StatusCode == HttpStatusCode.UnprocessableEntity));
        foreach (var response in responses.Where(r => r.StatusCode != HttpStatusCode.UnprocessableEntity))
        {
            await HttpAssert.ErrorAsync(response, HttpStatusCode.TooManyRequests, RedemptionErrorCodes.DeviceLocked);
        }
    }

    private static async Task AssertRedAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var body = await HttpAssert.ErrorAsync(response, status, code);
        Assert.Null(body.Errors[0].Field);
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

    private async Task<Dictionary<string, BsonDocument>> IndexesAsync(string collection) =>
        (await (await factory.Database.GetCollection<BsonDocument>(collection).Indexes.ListAsync(Ct)).ToListAsync(Ct))
            .ToDictionary(i => i["name"].AsString);
}
