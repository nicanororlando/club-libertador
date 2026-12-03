using ClubLibertador.Api.Modules.Billing.Features.Subscriptions;
using ClubLibertador.Api.Modules.Billing.Features.Webhooks;

namespace ClubLibertador.UnitTests.Modules.Billing;

public sealed class WebhookSignatureTests
{
    private const string Secret = "webhook-secret";
    private static readonly DateTimeOffset Now = new(2026, 2, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TryVerify_SignedHeader_IsAccepted() =>
        Assert.True(WebhookSignature.TryVerify(WebhookSignature.Sign("123456", "req-1", Secret, Now), "req-1", "123456", Secret, Now, out _));

    [Fact]
    public void TryVerify_MillisecondTimestamp_IsAccepted()
    {
        var ts = Now.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        var hash = System.Security.Cryptography.HMACSHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(Secret), System.Text.Encoding.UTF8.GetBytes(WebhookSignature.Manifest("9", "r", ts)));

        Assert.True(WebhookSignature.TryVerify($"ts={ts}, v1={Convert.ToHexStringLower(hash)}", "r", "9", Secret, Now, out _));
    }

    [Fact]
    public void Manifest_LowercasesAlphanumericIds_AndOmitsAMissingRequestId()
    {
        Assert.Equal("id:abc123;request-id:r-1;ts:10;", WebhookSignature.Manifest("ABC123", "r-1", "10"));
        Assert.Equal("id:a-B;ts:10;", WebhookSignature.Manifest("a-B", null, "10"));
    }

    [Theory]
    [InlineData("other-secret", "123456", "req-1", 0)]
    [InlineData(Secret, "999999", "req-1", 0)]
    [InlineData(Secret, "123456", "req-2", 0)]
    [InlineData(Secret, "123456", "req-1", 11)]
    [InlineData(Secret, "123456", "req-1", -11)]
    public void TryVerify_WrongSecretIdRequestOrStaleTimestamp_IsRejected(string signedWith, string dataId, string requestId, int minutesLate)
    {
        var header = WebhookSignature.Sign("123456", "req-1", signedWith, Now);

        Assert.False(WebhookSignature.TryVerify(header, requestId, dataId, Secret, Now.AddMinutes(minutesLate), out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("v1=abc")]
    [InlineData("ts=1769947200")]
    [InlineData("ts=abc,v1=00")]
    [InlineData("ts=1769947200,v1=not-hex")]
    [InlineData("ts=99999999999999999999,v1=00")]
    [InlineData("garbage")]
    public void TryVerify_MalformedHeader_IsRejected(string? header) =>
        Assert.False(WebhookSignature.TryVerify(header, "r", "1", Secret, Now, out _));

    [Fact]
    public void TryVerify_NoSecretConfigured_IsRejected() =>
        Assert.False(WebhookSignature.TryVerify(WebhookSignature.Sign("1", "r", Secret, Now), "r", "1", null, Now, out _));

    [Fact]
    public void TryVerify_Key_IsTheSameForTheSameSignedValues_AndChangesWithEachOfThem()
    {
        Assert.True(WebhookSignature.TryVerify(WebhookSignature.Sign("1", "r", Secret, Now), "r", "1", Secret, Now, out var key));
        Assert.True(WebhookSignature.TryVerify(WebhookSignature.Sign("1", "r", Secret, Now), "r", "1", Secret, Now.AddMinutes(5), out var replayed));
        Assert.True(WebhookSignature.TryVerify(WebhookSignature.Sign("2", "r", Secret, Now), "r", "2", Secret, Now, out var otherData));
        Assert.True(WebhookSignature.TryVerify(WebhookSignature.Sign("1", "s", Secret, Now), "s", "1", Secret, Now, out var otherRequest));
        Assert.True(WebhookSignature.TryVerify(WebhookSignature.Sign("1", "r", Secret, Now.AddSeconds(1)), "r", "1", Secret, Now, out var otherTime));
        Assert.False(WebhookSignature.TryVerify(WebhookSignature.Sign("1", "r", "other-secret", Now), "r", "1", Secret, Now, out var rejected));

        Assert.Matches("^[0-9a-f]{64}$", key);
        Assert.Equal(key, replayed);
        Assert.Equal(4, new HashSet<string>([key, otherData, otherRequest, otherTime], StringComparer.Ordinal).Count);
        Assert.Empty(rejected);
    }
}

public sealed class BillingRulesTests
{
    private static readonly DateTime Now = new(2026, 2, 1, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(10, null, 10)]
    [InlineData(null, 20, 20)]
    [InlineData(10, 20, 20)]
    [InlineData(-5, -1, 0)]
    [InlineData(null, null, 0)]
    public void AccessUntil_IsTheLaterOfTrialAndPaidPeriod_OrNow(int? trialDays, int? paidDays, int expectedDays)
    {
        var subscription = new BillingSubscriptionDocument
        {
            TrialEndsAt = trialDays is { } t ? Now.AddDays(t) : null,
            PaidThrough = paidDays is { } p ? Now.AddDays(p) : null,
        };

        Assert.Equal(Now.AddDays(expectedDays), BillingService.AccessUntil(subscription, Now));
    }

    [Theory]
    [InlineData("2026-02-01T02:00:00Z", 0, "2026-02-01T03:00:00Z")]
    [InlineData("2026-02-01T03:00:00Z", 0, "2026-02-02T03:00:00Z")]
    [InlineData("2026-02-01T05:00:00Z", 3, "2026-02-01T06:00:00Z")]
    [InlineData("2026-02-01T07:00:00Z", 3, "2026-02-02T06:00:00Z")]
    public void NextRun_IsTheNextWallClockTimeInBuenosAires(string now, int hour, string expected) =>
        Assert.Equal(
            DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
            BillingJobs.NextRun(DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture), new TimeOnly(hour, 0)));

    [Theory]
    [InlineData("CUSTOMER", true)]
    [InlineData("PREMIUM", true)]
    [InlineData("customer", false)]
    [InlineData("GOLD", false)]
    [InlineData(null, false)]
    public void CheckoutValidator_AcceptsOnlyThePlanCodes(string? plan, bool valid) =>
        Assert.Equal(valid, new CheckoutRequestValidator().Validate(new CheckoutRequest(plan)).IsValid);

    [Theory]
    [InlineData(1, true)]
    [InlineData(12, true)]
    [InlineData(0, false)]
    [InlineData(13, false)]
    [InlineData(null, false)]
    public void PauseValidator_AllowsOneToTwelveMonths(int? months, bool valid) =>
        Assert.Equal(valid, new PauseRequestValidator().Validate(new PauseRequest(months)).IsValid);
}
