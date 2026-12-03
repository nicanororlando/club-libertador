using System.Text;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Observability;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using ClubLibertador.Api.Modules.Catalog.Public;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.Api.Modules.Redemption.Features.Credentials;
using ClubLibertador.Api.Modules.Redemption.Features.Devices;
using ClubLibertador.Api.Modules.Redemption.Features.Insights;
using ClubLibertador.Api.Modules.Redemption.Features.Redemptions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MongoDB.Driver;
using NSubstitute;
using NSubstitute.Extensions;

namespace ClubLibertador.UnitTests.Modules.Redemption;

public sealed class DeviceSecretsTests
{
    [Fact]
    public void NewPairingCode_IsTwoGroupsOfFourCrockfordCharacters()
    {
        var code = DeviceSecrets.NewPairingCode();

        Assert.Matches("^[0-9A-HJKMNP-TV-Z]{4}-[0-9A-HJKMNP-TV-Z]{4}$", code);
        Assert.NotEqual(code, DeviceSecrets.NewPairingCode());
    }

    [Theory]
    [InlineData("ab12-cd34", "AB12CD34")]
    [InlineData(" AB12 CD34 ", "AB12CD34")]
    [InlineData("iL0o-1234", "11001234")]
    [InlineData("AB12-CD3", null)]
    [InlineData("AB12-CD345", null)]
    [InlineData("AB12-CD3U", null)]
    [InlineData("AB12-CD3Ñ", null)]
    [InlineData("AB12-CD34-AB12-CD34-AB", null)]
    [InlineData(null, null)]
    public void NormalizeCode_AcceptsCaseSeparatorsAndLookAlikes(string? typed, string? expected) =>
        Assert.Equal(expected, DeviceSecrets.NormalizeCode(typed));

    [Fact]
    public void Token_Is32RandomBytes_AndHashIsSha256Hex()
    {
        var token = DeviceSecrets.NewToken();

        Assert.Equal(43, token.Length);
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", DeviceSecrets.Hash("abc"));
    }

    [Theory]
    [InlineData("ABCD-1234", "Caja 1", true)]
    [InlineData("", "Caja 1", false)]
    [InlineData("ABCD-1234", " x ", false)]
    [InlineData("ABCD-1234", null, false)]
    [InlineData("ABCD-1234-ABCD-1234-AB", "Caja", false)]
    public void PairDeviceRequestValidator_NeedsACodeAndA2To40CharacterName(string? code, string? name, bool valid) =>
        Assert.Equal(valid, new PairDeviceRequestValidator().Validate(new PairDeviceRequest(code, name)).IsValid);
}

public sealed class RedemptionRulesTests
{
    private static readonly VisiblePromotion Promotion = new("p-1", "Promo", new DateTimeOffset(2099, 3, 31, 3, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Claims_None_HasNoClaim() =>
        Assert.Null(RedemptionClaims.For(Promotion, "m-1", DateTimeOffset.UnixEpoch));

    [Fact]
    public void Claims_OncePerDay_UsesTheBuenosAiresDate_AndExpiresADayAfterItEnds()
    {
        var limited = Promotion with { RedemptionLimit = RedemptionLimit.OncePerDay };
        var lateEvening = new DateTimeOffset(2099, 3, 10, 2, 59, 0, TimeSpan.Zero);

        var before = RedemptionClaims.For(limited, "m-1", lateEvening)!;
        var sameDay = RedemptionClaims.For(limited, "m-1", lateEvening.AddHours(-20))!;
        var after = RedemptionClaims.For(limited, "m-1", lateEvening.AddMinutes(2))!;
        var otherMember = RedemptionClaims.For(limited, "m-2", lateEvening)!;

        Assert.Equal(before.Id, sameDay.Id);
        Assert.NotEqual(before.Id, after.Id);
        Assert.NotEqual(before.Id, otherMember.Id);
        Assert.Equal(new DateTime(2099, 3, 11, 3, 0, 0, DateTimeKind.Utc), before.ExpiresAt);
        Assert.Equal("p-1", before.PromotionId);
    }

    [Fact]
    public void Claims_OncePerPromotion_IsTheSameEveryDay_HashedWithoutTheMemberId()
    {
        var limited = Promotion with { RedemptionLimit = RedemptionLimit.OncePerPromotion };

        var first = RedemptionClaims.For(limited, "member-uuid", DateTimeOffset.UnixEpoch)!;
        var later = RedemptionClaims.For(limited, "member-uuid", DateTimeOffset.UnixEpoch.AddDays(40))!;

        Assert.Equal(first.Id, later.Id);
        Assert.Equal(43, first.Id.Length);
        Assert.DoesNotContain("member-uuid", first.Id, StringComparison.Ordinal);
        Assert.Equal(Promotion.ExpiresAt.AddDays(1).UtcDateTime, first.ExpiresAt);
    }

    [Theory]
    [InlineData("v1.token", null, true)]
    [InlineData(null, "manzana,dorada", true)]
    [InlineData("v1.token", "manzana,dorada", false)]
    [InlineData(null, null, false)]
    [InlineData("", null, false)]
    [InlineData(null, "manzana", false)]
    [InlineData(null, "manzana,dorada,roja", false)]
    [InlineData(null, "manzana, ", false)]
    public void RequestValidator_NeedsExactlyTheTokenOrTwoWords(string? token, string? words, bool valid)
    {
        var request = new RedemptionRequest(token, words?.Split(','));

        Assert.Equal(valid, new RedemptionRequestValidator().Validate(request).IsValid);
    }

    [Fact]
    public void RequestValidator_RejectsALongToken() =>
        Assert.False(new RedemptionRequestValidator().Validate(new RedemptionRequest(new string('a', 65), null)).IsValid);

    [Theory]
    [InlineData("Ana", "Ana")]
    [InlineData("=SUM(A1)", "'=SUM(A1)")]
    [InlineData("+54", "'+54")]
    [InlineData("-1", "'-1")]
    [InlineData("@x", "'@x")]
    [InlineData("\tx", "'\tx")]
    [InlineData("a;b", "\"a;b\"")]
    [InlineData("dice \"hola\"", "\"dice \"\"hola\"\"\"")]
    [InlineData("dos\nlíneas", "\"dos\nlíneas\"")]
    [InlineData("", "")]
    public void Csv_Cell_EscapesFormulasAndSeparators(string value, string expected) =>
        Assert.Equal(expected, RedemptionsCsv.Cell(value));

    [Fact]
    public void Csv_Write_HasTheBomHeaderAndLocalDates()
    {
        var bytes = RedemptionsCsv.Write(
        [
            new RedemptionDocument
            {
                RedeemedAt = new DateTime(2099, 3, 10, 2, 5, 0, DateTimeKind.Utc),
                BusinessName = "Café",
                PromotionTitle = "2x1",
                MemberDisplayName = "Ana",
                Method = RedemptionMethod.Qr,
            },
        ]);

        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes[..3]);
        Assert.Equal("Fecha;Comercio;Promoción;Socio;Método\r\n09/03/2099 23:05;Café;2x1;Ana;QR\r\n", Encoding.UTF8.GetString(bytes[3..]));
    }

    [Theory]
    [InlineData(null, null, null, true)]
    [InlineData("2099-01-01", "2099-12-31", null, true)]
    [InlineData("2099-01-01", "2099-01-01", "b-1", true)]
    [InlineData("2098-01-01", "2099-01-01", null, true)]
    [InlineData("2098-01-01", "2099-01-02", null, false)]
    [InlineData("2099-02-01", "2099-01-31", null, false)]
    [InlineData("2099-1-1", null, null, false)]
    [InlineData(null, "31/01/2099", null, false)]
    public void SearchValidator_DatesAreInclusiveBusinessDaysUpToAYear(string? from, string? to, string? businessId, bool valid) =>
        Assert.Equal(valid, new AdminRedemptionSearchValidator().Validate(new AdminRedemptionSearch(from, to, businessId)).IsValid);

    [Fact]
    public void Search_ToFilter_CoversWholeBuenosAiresDays()
    {
        var filter = new AdminRedemptionSearch("2099-03-01", "2099-03-02", "b-1").ToFilter();

        Assert.Equal(
            (new DateTime(2099, 3, 1, 3, 0, 0, DateTimeKind.Utc), new DateTime(2099, 3, 3, 3, 0, 0, DateTimeKind.Utc), "b-1"),
            (filter.From, filter.To, filter.BusinessId));
        Assert.Equal((null, null), (new AdminRedemptionSearch(null, null, null).ToFilter().From, new AdminRedemptionSearch(null, null, null).ToFilter().To));
    }
}

public sealed class InsightsQueriesTests
{
    private readonly IRedemptionsRepository _redemptions = Substitute.For<IRedemptionsRepository>();
    private readonly InsightsQueries _queries;

    public InsightsQueriesTests() => _queries = new InsightsQueries(
        _redemptions,
        Substitute.For<IBusinessDirectory>(),
        new BusinessTime(new FakeTimeProvider(new DateTimeOffset(2099, 3, 10, 2, 0, 0, TimeSpan.Zero))));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Export_MoreThan10000Rows_Is400ExportTooLarge()
    {
        _redemptions.CountAsync(default!, Ct).ReturnsForAnyArgs(InsightsQueries.MaxExportRows + 1);

        var error = await Assert.ThrowsAsync<BadRequestException>(() => _queries.ExportAsync(new AdminRedemptionSearch(null, null, null), Ct));

        Assert.Equal("export_too_large", error.Code);
        await _redemptions.DidNotReceiveWithAnyArgs().ListAsync(default!, default, default, Ct);
    }

    [Fact]
    public void ExportFileName_UsesTheRange_AnOpenStartAndTodayInBuenosAires()
    {
        Assert.Equal("canjes-2099-03-01-2099-03-05.csv", _queries.ExportFileName(new AdminRedemptionSearch("2099-03-01", "2099-03-05", null)));
        Assert.Equal("canjes-inicio-2099-03-09.csv", _queries.ExportFileName(new AdminRedemptionSearch(null, null, null)));
    }
}

/// <summary>The redemption flow's order and failure paths, with the dependencies replaced.</summary>
public sealed class RedemptionsServiceTests : IDisposable
{
    private const string DevicePermit = $"{RateLimitPolicies.WordFailuresPerDevice}:device:d-1";
    private const string BusinessPermit = $"{RateLimitPolicies.WordFailuresPerBusiness}:business:b-1";
    private static readonly DateTimeOffset Now = new(2099, 3, 10, 15, 0, 0, TimeSpan.Zero);
    private readonly ICredentialVerifier _verifier = Substitute.For<ICredentialVerifier>();
    private readonly IRateLimiter _limiter = Substitute.For<IRateLimiter>();
    private readonly IMemberDirectory _members = Substitute.For<IMemberDirectory>();
    private readonly IBusinessDirectory _directory = Substitute.For<IBusinessDirectory>();
    private readonly IRedemptionsRepository _redemptions = Substitute.For<IRedemptionsRepository>();
    private readonly IMongoUnitOfWork _unitOfWork = Substitute.For<IMongoUnitOfWork>();
    private readonly ServiceProvider _metrics = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly CounterDevice _device = new("d-1", "b-1", "Caja") { BusinessName = "Café" };
    private readonly RedemptionsService _service;

    public RedemptionsServiceTests()
    {
        _limiter.TryReserveAsync(default!, default!, Ct)
            .ReturnsForAnyArgs(call => new RateLimitReservation(true, TimeSpan.Zero, $"{call.ArgAt<string>(0)}:{call.ArgAt<string>(1)}"));
        _verifier.ConsumeTokenAsync("t", "d-1", Arg.Any<CancellationToken>())
            .Returns(new CredentialCheck(new ConsumedCredential("c-1", "m-1", Now), null));
        _members.GetAsync("m-1", Arg.Any<CancellationToken>()).Returns(new MemberSummary("m-1", "ana@example.com", "Ana", PlanCode.Customer, true));
        _directory.GetVisiblePromotionAsync("b-1", Arg.Any<CancellationToken>()).Returns(new VisiblePromotion("p-1", "2x1", Now.AddDays(5)));
        _unitOfWork.RunAsync(default!, Ct).ReturnsForAnyArgs(call => call.Arg<Func<IClientSessionHandle, Task>>()(Substitute.For<IClientSessionHandle>()));
        _service = new RedemptionsService(
            _verifier,
            new WordAttemptLimits(_limiter),
            _members,
            _directory,
            _redemptions,
            Substitute.For<IOutbox>(),
            _unitOfWork,
            new RedemptionMetrics(new ClubApiMeter(_metrics.GetRequiredService<System.Diagnostics.Metrics.IMeterFactory>())),
            new FakeTimeProvider(Now),
            NullLogger<RedemptionsService>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _metrics.Dispose();

    [Fact]
    public async Task Redeem_Token_RecordsSnapshotsFromTheDeviceMemberAndPromotion()
    {
        var result = await _service.RedeemAsync(_device, new RedemptionRequest("t", null), Ct);

        Assert.Equal(("Ana", "2x1", Now, RedemptionMethod.Qr), (result.MemberDisplayName, result.PromotionTitle, result.RedeemedAt, result.Method));
        await _redemptions.Received(1).InsertAsync(
            Arg.Is<RedemptionDocument>(r => r.BusinessId == "b-1" && r.BusinessName == "Café" && r.DeviceId == "d-1" && r.CredentialId == "c-1" && r.MemberId == "m-1"),
            Arg.Any<IClientSessionHandle>(),
            Arg.Any<CancellationToken>());
        await _redemptions.DidNotReceiveWithAnyArgs().TryClaimAsync(default!, default!, Ct);
        await _limiter.DidNotReceiveWithAnyArgs().TryReserveAsync(default!, default!, Ct);
    }

    [Fact]
    public async Task Redeem_MemberNotEntitled_Is422_AfterTheCredentialWasConsumed_AndRecordsNothing()
    {
        _members.GetAsync("m-1", Arg.Any<CancellationToken>()).Returns(new MemberSummary("m-1", "ana@example.com", "Ana", null, false));

        var error = await Assert.ThrowsAsync<UnprocessableException>(() => _service.RedeemAsync(_device, new RedemptionRequest("t", null), Ct));

        Assert.Equal(RedemptionErrorCodes.MembershipInactive, error.Code);
        await _verifier.Received(1).ConsumeTokenAsync("t", "d-1", Arg.Any<CancellationToken>());
        await _unitOfWork.DidNotReceiveWithAnyArgs().RunAsync(default!, Ct);
    }

    [Fact]
    public async Task Redeem_WordsWhileLocked_Is429_WithoutLookingTheWordsUp_AndHoldsNoPermit()
    {
        _limiter.TryReserveAsync(RateLimitPolicies.WordFailuresPerBusiness, "business:b-1", Arg.Any<CancellationToken>())
            .Returns(new RateLimitReservation(false, TimeSpan.FromMinutes(4), "business"));

        var error = await Assert.ThrowsAsync<TooManyRequestsException>(
            () => _service.RedeemAsync(_device, new RedemptionRequest(null, ["pera", "verde"]), Ct));

        Assert.Equal((RedemptionErrorCodes.DeviceLocked, TimeSpan.FromMinutes(4)), (error.Code, error.RetryAfter));
        await _verifier.DidNotReceiveWithAnyArgs().ConsumeWordsAsync(default!, default!, default!, Ct);
        await _limiter.Received(1).ReleaseAsync(Arg.Is<RateLimitReservation>(r => r.CounterKey == DevicePermit), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Redeem_WordsWhileTheDeviceIsLocked_Is429_WithoutTouchingTheBusinessWindow()
    {
        _limiter.TryReserveAsync(RateLimitPolicies.WordFailuresPerDevice, "device:d-1", Arg.Any<CancellationToken>())
            .Returns(new RateLimitReservation(false, TimeSpan.FromMinutes(7), "device"));

        var error = await Assert.ThrowsAsync<TooManyRequestsException>(
            () => _service.RedeemAsync(_device, new RedemptionRequest(null, ["pera", "verde"]), Ct));

        Assert.Equal(TimeSpan.FromMinutes(7), error.RetryAfter);
        await _limiter.DidNotReceive().TryReserveAsync(RateLimitPolicies.WordFailuresPerBusiness, Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _limiter.DidNotReceiveWithAnyArgs().ReleaseAsync(default!, Ct);
    }

    [Fact]
    public async Task Redeem_Words_ReservesTheAttemptBeforeLookingThemUp_AndGivesItBackWhenTheyMatch()
    {
        _verifier.ConsumeWordsAsync("pera", "verde", "d-1", Arg.Any<CancellationToken>())
            .Returns(new CredentialCheck(new ConsumedCredential("c-1", "m-1", Now), null));

        var result = await _service.RedeemAsync(_device, new RedemptionRequest(null, ["pera", "verde"]), Ct);

        Assert.Equal(RedemptionMethod.Words, result.Method);
        Received.InOrder(() =>
        {
            _limiter.TryReserveAsync(RateLimitPolicies.WordFailuresPerDevice, "device:d-1", Arg.Any<CancellationToken>());
            _limiter.TryReserveAsync(RateLimitPolicies.WordFailuresPerBusiness, "business:b-1", Arg.Any<CancellationToken>());
            _verifier.ConsumeWordsAsync("pera", "verde", "d-1", Arg.Any<CancellationToken>());
            _limiter.ReleaseAsync(Arg.Is<RateLimitReservation>(r => r.CounterKey == DevicePermit), Arg.Any<CancellationToken>());
            _limiter.ReleaseAsync(Arg.Is<RateLimitReservation>(r => r.CounterKey == BusinessPermit), Arg.Any<CancellationToken>());
        });
    }

    [Theory]
    [InlineData((int)CredentialFailure.Invalid, RedemptionErrorCodes.CredentialInvalid, 1)]
    [InlineData((int)CredentialFailure.Expired, RedemptionErrorCodes.CredentialExpired, 0)]
    [InlineData((int)CredentialFailure.Used, RedemptionErrorCodes.CredentialUsed, 0)]
    [InlineData((int)CredentialFailure.Ambiguous, RedemptionErrorCodes.AmbiguousCode, 0)]
    public async Task Redeem_WordsFailure_MapsToItsCode_AndOnlyUnknownWordsCountAsAFailedAttempt(int failure, string code, int counted)
    {
        _verifier.ConsumeWordsAsync("pera", "verde", "d-1", Arg.Any<CancellationToken>()).Returns(CredentialCheck.Failed((CredentialFailure)failure));

        var error = await Assert.ThrowsAnyAsync<ApiException>(() => _service.RedeemAsync(_device, new RedemptionRequest(null, ["pera", "verde"]), Ct));

        Assert.Equal(code, error.Code);
        await _limiter.Received(1).TryReserveAsync(RateLimitPolicies.WordFailuresPerDevice, "device:d-1", Arg.Any<CancellationToken>());
        await _limiter.Received(1).TryReserveAsync(RateLimitPolicies.WordFailuresPerBusiness, "business:b-1", Arg.Any<CancellationToken>());
        await _limiter.Received(1 - counted).ReleaseAsync(Arg.Is<RateLimitReservation>(r => r.CounterKey == DevicePermit), Arg.Any<CancellationToken>());
        await _limiter.Received(1 - counted).ReleaseAsync(Arg.Is<RateLimitReservation>(r => r.CounterKey == BusinessPermit), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Redeem_WordsLookupFails_KeepsTheAttemptCounted()
    {
        _verifier.ConsumeWordsAsync("pera", "verde", "d-1", Arg.Any<CancellationToken>())
            .Returns(Task.FromException<CredentialCheck>(new DependencyUnavailableException(MongoUnitOfWork.BusyCode)));

        await Assert.ThrowsAsync<DependencyUnavailableException>(() => _service.RedeemAsync(_device, new RedemptionRequest(null, ["pera", "verde"]), Ct));

        await _limiter.DidNotReceiveWithAnyArgs().ReleaseAsync(default!, Ct);
    }

    [Fact]
    public async Task Redeem_LimitClaimTaken_Is422WithTheLimit_AndInsertsNoRedemption()
    {
        _directory.GetVisiblePromotionAsync("b-1", Arg.Any<CancellationToken>())
            .Returns(new VisiblePromotion("p-1", "2x1", Now.AddDays(5), RedemptionLimit.OncePerPromotion));
        _redemptions.TryClaimAsync(default!, default!, Ct).ReturnsForAnyArgs(false);

        var error = await Assert.ThrowsAsync<UnprocessableException>(() => _service.RedeemAsync(_device, new RedemptionRequest("t", null), Ct));

        Assert.Equal((RedemptionErrorCodes.LimitReached, "ONCE_PER_PROMOTION"), (error.Code, (string?)error.Detail?["limit"]));
        await _redemptions.DidNotReceiveWithAnyArgs().InsertAsync(default!, default!, Ct);
    }

    [Fact]
    public async Task Redeem_ClaimStillConflictingAfterRetries_Is422LimitReached()
    {
        _directory.GetVisiblePromotionAsync("b-1", Arg.Any<CancellationToken>())
            .Returns(new VisiblePromotion("p-1", "2x1", Now.AddDays(5), RedemptionLimit.OncePerDay));
        var conflict = new DependencyUnavailableException(MongoUnitOfWork.BusyCode);
        _unitOfWork.Configure().RunAsync(default!, Ct).ReturnsForAnyArgs(Task.FromException(conflict));

        var error = await Assert.ThrowsAsync<UnprocessableException>(() => _service.RedeemAsync(_device, new RedemptionRequest("t", null), Ct));

        Assert.Equal("ONCE_PER_DAY", (string?)error.Detail?["limit"]);
    }
}

public sealed class RedemptionsCapacitySeedTests
{
    [Fact]
    public void RedeemedAt_OverTheDefaultVolume_SpreadsEvenlyWithinTheSpanWithoutOverflow()
    {
        var now = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);
        var span = now - now.AddMonths(-24);
        const int count = 50_000;

        var times = Enumerable.Range(0, count).Select(i => RedemptionsCapacitySeedContributor.RedeemedAt(now, span, i, count)).ToList();

        Assert.All(times, t => Assert.InRange(t, now - span, now));
        Assert.True(times.Zip(times.Skip(1)).All(p => p.Second < p.First));
        Assert.Equal(now - span + TimeSpan.FromTicks(span.Ticks / (count + 1)), times[^1], TimeSpan.FromTicks(1));
    }
}
