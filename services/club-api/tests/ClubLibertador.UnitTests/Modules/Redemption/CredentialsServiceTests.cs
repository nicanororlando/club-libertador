using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.Observability;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.Api.Modules.Redemption.Features.Credentials;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace ClubLibertador.UnitTests.Modules.Redemption;

public sealed class CredentialsServiceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 7, 450, TimeSpan.Zero);
    private static readonly DateTimeOffset IssuedAt = new(2026, 6, 1, 12, 0, 7, TimeSpan.Zero);
    private readonly ICredentialsRepository _credentials = Substitute.For<ICredentialsRepository>();
    private readonly IMemberDirectory _members = Substitute.For<IMemberDirectory>();
    private readonly ServiceProvider _metrics = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly CredentialTokenCodec _codec = CredentialTokenCodecTests.Codec("key-0123456789-0123456789-0123456789-abcdef");
    private readonly CredentialsService _service;

    public CredentialsServiceTests()
    {
        _members.GetAsync("m-1", Arg.Any<CancellationToken>()).Returns(new MemberSummary("m-1", "ana@example.com", "Ana", PlanCode.Premium, true));
        _credentials.TryInsertAsync(default!, Ct).ReturnsForAnyArgs(true);
        _service = new CredentialsService(
            _credentials,
            new CredentialWords(["manzana,f"], ["dorado,dorada"]),
            _codec,
            _members,
            Options.Create(new AppOptions { PublicUrl = "https://club.example/" }),
            new CredentialMetrics(new ClubApiMeter(_metrics.GetRequiredService<System.Diagnostics.Metrics.IMeterFactory>())),
            new FakeTimeProvider(Now),
            NullLogger<CredentialsService>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _metrics.Dispose();

    [Fact]
    public async Task Issue_ReturnsTheQrLinkWordsExpiryAndMember()
    {
        var response = await _service.IssueAsync("m-1", Ct);

        Assert.StartsWith("https://club.example/r/v1.", response.QrUrl.AbsoluteUri, StringComparison.Ordinal);
        Assert.Equal(["manzana", "dorada"], response.Words);
        Assert.Equal((IssuedAt.AddSeconds(45), 25, "Ana", PlanCode.Premium), (response.ExpiresAt, response.RefreshAfterSeconds, response.MemberDisplayName, response.Plan));
        var token = response.QrUrl.AbsolutePath["/r/".Length..];
        var decoded = _codec.Decode(token, Now);
        Assert.Equal((CredentialTokenStatus.Valid, IssuedAt.AddSeconds(45)), (decoded.Status, decoded.ExpiresAt));
        await _credentials.Received(1).TryInsertAsync(
            Arg.Is<CredentialDocument>(c => c.PublicId == decoded.CredentialId && c.MemberId == "m-1" && c.WordsKey == "manzana dorada"
                && c.IssuedAt == IssuedAt.UtcDateTime && c.ExpiresAt == IssuedAt.AddSeconds(45).UtcDateTime
                && c.Window == IssuedAt.ToUnixTimeSeconds() / 30 && c.UsedAt == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Issue_WordsInUse_DrawsAnotherPair()
    {
        _credentials.ExistsUnexpiredAsync("manzana dorada", IssuedAt.UtcDateTime, Arg.Any<CancellationToken>()).Returns(true, true, false);

        await _service.IssueAsync("m-1", Ct);

        await _credentials.Received(3).ExistsUnexpiredAsync("manzana dorada", IssuedAt.UtcDateTime, Arg.Any<CancellationToken>());
        await _credentials.ReceivedWithAnyArgs(1).TryInsertAsync(default!, Ct);
    }

    [Fact]
    public async Task Issue_UniqueIndexRace_DrawsAnotherPair()
    {
        _credentials.TryInsertAsync(default!, Ct).ReturnsForAnyArgs(false, true);

        await _service.IssueAsync("m-1", Ct);

        await _credentials.ReceivedWithAnyArgs(2).TryInsertAsync(default!, Ct);
    }

    [Fact]
    public async Task Issue_RetriesExhausted_Throws503()
    {
        _credentials.ExistsUnexpiredAsync(default!, default, Ct).ReturnsForAnyArgs(true);

        var exception = await Assert.ThrowsAsync<DependencyUnavailableException>(() => _service.IssueAsync("m-1", Ct));

        Assert.Equal(CredentialErrorCodes.Unavailable, exception.Code);
        await _credentials.ReceivedWithAnyArgs(CredentialsService.MaxWordRetries + 1).ExistsUnexpiredAsync(default!, default, Ct);
        await _credentials.DidNotReceiveWithAnyArgs().TryInsertAsync(default!, Ct);
    }

    [Fact]
    public async Task Issue_MemberGone_Throws() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.IssueAsync("m-9", Ct));
}

public sealed class CredentialVerifierTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly ICredentialsRepository _credentials = Substitute.For<ICredentialsRepository>();
    private readonly CredentialTokenCodec _codec = CredentialTokenCodecTests.Codec("key-0123456789-0123456789-0123456789-abcdef");
    private readonly CredentialVerifier _verifier;

    public CredentialVerifierTests() => _verifier = new CredentialVerifier(_credentials, _codec, new FakeTimeProvider(Now));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ConsumeToken_Valid_ConsumesItForTheDevice()
    {
        var id = CredentialTokenCodec.NewCredentialId();
        _credentials.TryConsumeAsync(id, "d-1", Now.UtcDateTime, Arg.Any<CancellationToken>()).Returns(Credential(id, used: true));

        var check = await _verifier.ConsumeTokenAsync(_codec.Encode(id, Now.AddSeconds(30)), "d-1", Ct);

        Assert.Equal(new ConsumedCredential(id, "m-1", Now.AddSeconds(-10)), check.Credential);
        Assert.Null(check.Failure);
    }

    [Fact]
    public async Task ConsumeToken_InvalidOrExpired_DoesNotTouchTheStore()
    {
        var invalid = await _verifier.ConsumeTokenAsync("v1.forged", "d-1", Ct);
        var expired = await _verifier.ConsumeTokenAsync(_codec.Encode(CredentialTokenCodec.NewCredentialId(), Now), "d-1", Ct);

        Assert.Equal((CredentialFailure.Invalid, CredentialFailure.Expired), (invalid.Failure, expired.Failure));
        await _credentials.DidNotReceiveWithAnyArgs().TryConsumeAsync(default!, default!, default, Ct);
    }

    [Fact]
    public async Task ConsumeToken_NotConsumed_ExplainsWhy()
    {
        var used = CredentialTokenCodec.NewCredentialId();
        var expired = CredentialTokenCodec.NewCredentialId();
        _credentials.FindAsync(used, Arg.Any<CancellationToken>()).Returns(Credential(used, used: true));
        _credentials.FindAsync(expired, Arg.Any<CancellationToken>()).Returns(Credential(expired, used: false));

        var checks = await Task.WhenAll(
            _verifier.ConsumeTokenAsync(_codec.Encode(used, Now.AddSeconds(30)), "d-1", Ct),
            _verifier.ConsumeTokenAsync(_codec.Encode(expired, Now.AddSeconds(30)), "d-1", Ct),
            _verifier.ConsumeTokenAsync(_codec.Encode(CredentialTokenCodec.NewCredentialId(), Now.AddSeconds(30)), "d-1", Ct));

        Assert.Equal([CredentialFailure.Used, CredentialFailure.Expired, CredentialFailure.Invalid], checks.Select(c => c.Failure));
    }

    [Fact]
    public async Task ConsumeWords_NoneOneOrTwoMatches()
    {
        _credentials.FindUnexpiredByWordsAsync("manzana dorada", Now.UtcDateTime, 2, Arg.Any<CancellationToken>()).Returns([Credential("c-1", used: false)]);
        _credentials.FindUnexpiredByWordsAsync("limon azul", Now.UtcDateTime, 2, Arg.Any<CancellationToken>())
            .Returns([Credential("c-2", used: false), Credential("c-3", used: false)]);
        _credentials.FindUnexpiredByWordsAsync("pera roja", Now.UtcDateTime, 2, Arg.Any<CancellationToken>()).Returns([]);
        _credentials.TryConsumeAsync("c-1", "d-1", Now.UtcDateTime, Arg.Any<CancellationToken>()).Returns(Credential("c-1", used: true));

        var one = await _verifier.ConsumeWordsAsync(" Manzana ", "DORADA", "d-1", Ct);
        var two = await _verifier.ConsumeWordsAsync("limón", "azul", "d-1", Ct);
        var none = await _verifier.ConsumeWordsAsync("pera", "roja", "d-1", Ct);

        Assert.Equal("c-1", one.Credential?.CredentialId);
        Assert.Equal((CredentialFailure.Ambiguous, CredentialFailure.Invalid), (two.Failure, none.Failure));
    }

    private static CredentialDocument Credential(string id, bool used) => new()
    {
        PublicId = id,
        MemberId = "m-1",
        WordsKey = "manzana dorada",
        IssuedAt = Now.AddSeconds(-10).UtcDateTime,
        ExpiresAt = Now.AddSeconds(35).UtcDateTime,
        UsedAt = used ? Now.UtcDateTime : null,
    };
}
