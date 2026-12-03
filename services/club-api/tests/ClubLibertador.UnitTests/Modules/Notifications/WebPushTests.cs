using System.Buffers.Binary;
using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ClubLibertador.Api.Modules.Notifications.Features.NewPromotions;
using ClubLibertador.Api.Modules.Notifications.Features.Push;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using MongoDB.Driver;
using NSubstitute;

namespace ClubLibertador.UnitTests.Modules.Notifications;

public sealed class WebPushTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Encrypt_Rfc8291AppendixA_ProducesTheExampleMessage()
    {
        using var sender = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = WebPushKeys.ToPoint(B64("BP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A8")),
            D = B64("yfWPiYE-n46HLnH0KqZOF1fJJU3MYrct3AELtAQ-oRw"),
        });

        var body = WebPushEncryption.Encrypt(
            "When I grow up, I want to be a watermelon"u8,
            B64("BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4"),
            B64("BTBZMqHH6r4Tts7J_aSIgg"),
            sender,
            B64("DGv6ra1nlYgDCS1FRnbzlw"));

        Assert.Equal(
            "DGv6ra1nlYgDCS1FRnbzlwAAEABBBP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A_yl95bQpu6cVPTpK4Mqgkf1CXztLVBSt2Ks3oZwbuwXPXLWyouBWLVWGNWQexSgSxsj_Qulcy4a-fN",
            Base64Url.EncodeToString(body));
    }

    [Fact]
    public void Encrypt_RandomKeys_DecryptsWithTheUserAgentKey()
    {
        using var userAgent = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var publicKey = Base64Url.EncodeToString(WebPushKeys.ToUncompressedPoint(userAgent.ExportParameters(false).Q));
        var auth = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));

        var body = WebPushEncryption.Encrypt("hola"u8, publicKey, auth);

        Assert.Equal("hola", Encoding.UTF8.GetString(Decrypt(body, userAgent, Base64Url.DecodeFromChars(auth))));
        Assert.Throws<ArgumentException>(() => WebPushEncryption.Encrypt(new byte[WebPushEncryption.MaxPlaintextLength + 1], publicKey, auth));
    }

    [Fact]
    public void VapidToken_IsAnEs256JwtForTheAudience_SignedByThePrivateKey()
    {
        var keys = VapidKeyPair.Generate();

        var token = VapidToken.Create(keys, "mailto:ops@example.com", "https://fcm.googleapis.com", Now.AddHours(12));

        var parts = token.Split('.');
        Assert.Equal("""{"typ":"JWT","alg":"ES256"}""", Encoding.UTF8.GetString(Base64Url.DecodeFromChars(parts[0])));
        using var claims = JsonDocument.Parse(Base64Url.DecodeFromChars(parts[1]));
        Assert.Equal("https://fcm.googleapis.com", claims.RootElement.GetProperty("aud").GetString());
        Assert.Equal(Now.AddHours(12).ToUnixTimeSeconds(), claims.RootElement.GetProperty("exp").GetInt64());
        Assert.Equal("mailto:ops@example.com", claims.RootElement.GetProperty("sub").GetString());
        using var verifier = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = WebPushKeys.ToPoint(keys.PublicKeyBytes()) });
        Assert.True(verifier.VerifyData(
            Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"), Base64Url.DecodeFromChars(parts[2]), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        Assert.Equal($"vapid t={token}, k={keys.PublicKey}", VapidToken.AuthorizationHeader(token, keys));
    }

    [Fact]
    public void VapidKeyPair_IsValidOnlyForAMatchingP256Pair()
    {
        var keys = VapidKeyPair.Generate();
        var other = VapidKeyPair.Generate();

        Assert.True(keys.IsValid());
        Assert.False(new VapidKeyPair(keys.PublicKey, other.PrivateKey).IsValid());
        Assert.False(new VapidKeyPair("pending-owner", keys.PrivateKey).IsValid());
        Assert.False(new VapidKeyPair(keys.PublicKey, "pending-owner").IsValid());
        Assert.False(new VapidKeyPair(keys.PublicKey[..20], keys.PrivateKey).IsValid());
    }

    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc", true)]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/abc", true)]
    [InlineData("https://web.push.apple.com/QGx", true)]
    [InlineData("https://wns2-par02p.notify.windows.com/w/?token=x", true)]
    [InlineData("https://FCM.googleapis.com/fcm/send/abc", true)]
    [InlineData("http://fcm.googleapis.com/fcm/send/abc", false)]
    [InlineData("https://fcm.googleapis.com:444/fcm/send/abc", false)]
    [InlineData("https://user:pass@fcm.googleapis.com/fcm/send/abc", false)]
    [InlineData("https://push.apple.com/x", false)]
    [InlineData("https://evilpush.apple.com/x", false)]
    [InlineData("https://fcm.googleapis.com.evil.example/x", false)]
    [InlineData("https://127.0.0.1/x", false)]
    [InlineData("/relative", false)]
    [InlineData(null, false)]
    public void PushServices_AllowOnlyKnownHttpsHosts(string? endpoint, bool allowed) =>
        Assert.Equal(allowed, PushServices.IsAllowed(endpoint));

    [Fact]
    public void WebPushKeys_ValidateTheBrowsersKeys()
    {
        var (p256dh, auth) = BrowserKeys();

        Assert.True(WebPushKeys.IsValidPublicKey(p256dh));
        Assert.True(WebPushKeys.IsValidAuthSecret(auth));
        Assert.False(WebPushKeys.IsValidPublicKey(Base64Url.EncodeToString([0x04, .. new byte[64]])));
        Assert.False(WebPushKeys.IsValidPublicKey(p256dh[..40]));
        Assert.False(WebPushKeys.IsValidPublicKey("not base64!"));
        Assert.False(WebPushKeys.IsValidPublicKey(null));
        Assert.False(WebPushKeys.IsValidAuthSecret(Base64Url.EncodeToString(new byte[15])));
        Assert.False(WebPushKeys.IsValidAuthSecret("@@"));
    }

    [Theory]
    [InlineData(null, null, null, 50, true)]
    [InlineData("", "pending-owner", null, 50, true)]
    [InlineData("generated", "generated", "mailto:ops@example.com", 50, true)]
    [InlineData("generated", "generated", "https://clublibertador.com/contacto", 50, true)]
    [InlineData("generated", "generated", "http://clublibertador.com", 50, false)]
    [InlineData("generated", "generated", "mailto:", 50, false)]
    [InlineData("generated", "generated", null, 50, false)]
    [InlineData("generated", "pending-owner", "mailto:ops@example.com", 50, false)]
    [InlineData("generated", null, "mailto:ops@example.com", 50, false)]
    [InlineData(null, null, null, 0, false)]
    [InlineData(null, null, null, 1001, false)]
    public void Options_RequireAMatchingPairOnceThePublicKeyIsSet(string? publicKey, string? privateKey, string? subject, int rate, bool valid)
    {
        var keys = VapidKeyPair.Generate();
        var options = new WebPushOptions
        {
            PublicKey = publicKey == "generated" ? keys.PublicKey : publicKey,
            PrivateKey = privateKey == "generated" ? keys.PrivateKey : privateKey,
            Subject = subject,
            SendsPerSecond = rate,
        };

        Assert.Equal(valid, WebPushOptions.IsValid(options));
    }

    [Theory]
    [InlineData(HttpStatusCode.Created, "Delivered")]
    [InlineData(HttpStatusCode.OK, "Delivered")]
    [InlineData(HttpStatusCode.NotFound, "Gone")]
    [InlineData(HttpStatusCode.Gone, "Gone")]
    [InlineData(HttpStatusCode.TooManyRequests, "Failed")]
    [InlineData(HttpStatusCode.BadRequest, "Failed")]
    [InlineData(HttpStatusCode.InternalServerError, "Failed")]
    public async Task Sender_MapsThePushServiceAnswer(HttpStatusCode status, string expected)
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(status));

        var outcome = await Sender(handler).SendAsync(Target(), Message, Ct);

        Assert.Equal(Enum.Parse<PushOutcome>(expected), outcome);
    }

    [Fact]
    public async Task Sender_PostsAnEncryptedMessageWithVapidAndTheHeaders()
    {
        using var userAgent = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var auth = RandomNumberGenerator.GetBytes(16);
        var target = new PushTarget(
            "https://fcm.googleapis.com/fcm/send/abc",
            Base64Url.EncodeToString(WebPushKeys.ToUncompressedPoint(userAgent.ExportParameters(false).Q)),
            Base64Url.EncodeToString(auth));
        HttpRequestMessage? sent = null;
        byte[]? body = null;
        var handler = new StubHandler(async request =>
        {
            sent = request;
            body = await request.Content!.ReadAsByteArrayAsync();
            return new HttpResponseMessage(HttpStatusCode.Created);
        });
        var keys = VapidKeyPair.Generate();

        await Sender(handler, keys).SendAsync(target, Message, Ct);

        Assert.Equal((HttpMethod.Post, "https://fcm.googleapis.com/fcm/send/abc"), (sent!.Method, sent.RequestUri!.ToString()));
        Assert.Equal("43200", sent.Headers.GetValues("TTL").Single());
        Assert.Equal("normal", sent.Headers.GetValues("Urgency").Single());
        Assert.Equal("aes128gcm", sent.Content!.Headers.ContentEncoding.Single());
        Assert.StartsWith("vapid t=", sent.Headers.GetValues("Authorization").Single(), StringComparison.Ordinal);
        Assert.EndsWith($", k={keys.PublicKey}", sent.Headers.GetValues("Authorization").Single(), StringComparison.Ordinal);
        Assert.False(sent.Headers.Contains("X-Correlation-Id"));
        var payload = JsonSerializer.Deserialize<PushMessage>(Decrypt(body!, userAgent, auth), JsonSerializerOptions.Web);
        Assert.Equal(Message, payload);
    }

    [Fact]
    public async Task Sender_NetworkFailureOrTimeout_IsAFailure_AndADisallowedHostIsNeverCalled()
    {
        var calls = 0;
        var failing = new StubHandler(new Func<HttpRequestMessage, HttpResponseMessage>(_ =>
        {
            calls++;
            throw new HttpRequestException("connection refused");
        }));
        var timingOut = new StubHandler(new Func<HttpRequestMessage, HttpResponseMessage>(_ => throw new TaskCanceledException("timeout")));

        Assert.Equal(PushOutcome.Failed, await Sender(failing).SendAsync(Target(), Message, Ct));
        Assert.Equal(PushOutcome.Failed, await Sender(timingOut).SendAsync(Target(), Message, Ct));
        Assert.Equal(PushOutcome.Failed, await Sender(failing).SendAsync(Target("https://evil.example.com/x"), Message, Ct));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Sender_PushOff_DoesNotCall()
    {
        var calls = 0;
        var handler = new StubHandler(_ =>
        {
            calls++;
            return new HttpResponseMessage(HttpStatusCode.Created);
        });
        var provider = Provider(new WebPushOptions(), Environments.Production);

        var outcome = await new WebPushSender(new HttpClient(handler), provider, NullLogger<WebPushSender>.Instance).SendAsync(Target(), Message, Ct);

        Assert.Equal((PushOutcome.Failed, 0), (outcome, calls));
    }

    [Fact]
    public void KeyProvider_CachesTheTokenPerOrigin_AndRenewsItBeforeItExpires()
    {
        var keys = VapidKeyPair.Generate();
        var time = new FakeTimeProvider(Now);
        var provider = Provider(new WebPushOptions { PublicKey = keys.PublicKey, PrivateKey = keys.PrivateKey, Subject = "mailto:a@b.c" }, Environments.Production, time);

        var first = provider.AuthorizationFor(new Uri("https://fcm.googleapis.com/fcm/send/a"));
        var sameOrigin = provider.AuthorizationFor(new Uri("https://fcm.googleapis.com/fcm/send/b"));
        var otherOrigin = provider.AuthorizationFor(new Uri("https://updates.push.services.mozilla.com/wpush/v2/x"));
        time.Advance(TimeSpan.FromHours(11) + TimeSpan.FromSeconds(1));
        var renewed = provider.AuthorizationFor(new Uri("https://fcm.googleapis.com/fcm/send/a"));

        Assert.Equal(first, sameOrigin);
        Assert.NotEqual(first, otherOrigin);
        Assert.NotEqual(first, renewed);
    }

    [Fact]
    public async Task KeyProvider_NotConfiguredOutsideDevelopment_StaysOff()
    {
        var provider = Provider(new WebPushOptions(), Environments.Production);

        await provider.SeedAsync(Ct);

        Assert.Null(provider.Keys);
        Assert.Null(provider.AuthorizationFor(new Uri("https://fcm.googleapis.com/x")));
    }

    [Fact]
    public async Task Throttle_LetsTheConfiguredRateThrough_ThenQueues()
    {
        using var throttle = new PushThrottle(3, autoReplenish: false);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        for (var i = 0; i < 3; i++)
        {
            Assert.True(throttle.WaitAsync(cancel.Token).AsTask().IsCompletedSuccessfully);
        }

        var fourth = throttle.WaitAsync(cancel.Token).AsTask();
        Assert.False(fourth.IsCompleted);
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fourth);
    }

    [Fact]
    public void Throttle_FromOptions_UsesTheConfiguredRate()
    {
        using var throttle = new PushThrottle(Options.Create(new WebPushOptions { SendsPerSecond = 1 }));

        Assert.True(throttle.WaitAsync(Ct).AsTask().IsCompletedSuccessfully);
    }

    private static readonly PushMessage Message = new("Café del Parque publicó una promoción", "2x1", "/promociones/p-1");

    private static PushTarget Target(string endpoint = "https://fcm.googleapis.com/fcm/send/abc")
    {
        var (p256dh, auth) = BrowserKeys();
        return new PushTarget(endpoint, p256dh, auth);
    }

    private static WebPushSender Sender(HttpMessageHandler handler, VapidKeyPair? keys = null)
    {
        keys ??= VapidKeyPair.Generate();
        var provider = Provider(new WebPushOptions { PublicKey = keys.PublicKey, PrivateKey = keys.PrivateKey, Subject = "mailto:a@b.c" }, Environments.Production);
        return new WebPushSender(new HttpClient(handler), provider, NullLogger<WebPushSender>.Instance);
    }

    private static VapidKeyProvider Provider(WebPushOptions options, string environment, TimeProvider? time = null)
    {
        var host = Substitute.For<IHostEnvironment>();
        host.EnvironmentName.Returns(environment);
        return new VapidKeyProvider(
            Options.Create(options), Substitute.For<IMongoDatabase>(), host, time ?? new FakeTimeProvider(Now), NullLogger<VapidKeyProvider>.Instance);
    }

    private static (string P256dh, string Auth) BrowserKeys()
    {
        using var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        return (Base64Url.EncodeToString(WebPushKeys.ToUncompressedPoint(key.ExportParameters(false).Q)), Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16)));
    }

    private static byte[] B64(string value) => Base64Url.DecodeFromChars(value);

    /// <summary>The user agent's side of RFC 8291, to prove the sender's output decrypts.</summary>
    private static byte[] Decrypt(byte[] body, ECDiffieHellman userAgent, byte[] auth)
    {
        var salt = body[..16];
        Assert.Equal((uint)WebPushEncryption.RecordSize, BinaryPrimitives.ReadUInt32BigEndian(body.AsSpan(16, 4)));
        var senderPublic = body[21..(21 + body[20])];
        using var sender = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = WebPushKeys.ToPoint(senderPublic) });
        var shared = userAgent.DeriveRawSecretAgreement(sender.PublicKey);
        var userAgentPublic = WebPushKeys.ToUncompressedPoint(userAgent.ExportParameters(false).Q);
        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, 32, auth, [.. "WebPush: info\0"u8, .. userAgentPublic, .. senderPublic]);
        var prk = HKDF.Extract(HashAlgorithmName.SHA256, ikm, salt);
        var cek = HKDF.Expand(HashAlgorithmName.SHA256, prk, 16, "Content-Encoding: aes128gcm\0"u8.ToArray());
        var nonce = HKDF.Expand(HashAlgorithmName.SHA256, prk, 12, "Content-Encoding: nonce\0"u8.ToArray());
        var cipher = body[(21 + senderPublic.Length)..];
        var plain = new byte[cipher.Length - 16];
        using var aes = new AesGcm(cek, 16);
        aes.Decrypt(nonce, cipher[..^16], cipher[^16..], plain);
        Assert.Equal(0x02, plain[^1]);
        return plain[..^1];
    }

    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
            : this(request => Task.FromResult(respond(request)))
        {
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => respond(request);
    }
}
