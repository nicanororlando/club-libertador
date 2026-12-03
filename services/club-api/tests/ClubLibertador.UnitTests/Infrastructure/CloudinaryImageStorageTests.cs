using System.Net;
using System.Text;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.Media;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Stub = ClubLibertador.UnitTests.Modules.Billing.MercadoPagoClientTests.Stub;

namespace ClubLibertador.UnitTests.Infrastructure;

public sealed class CloudinaryImageStorageTests
{
    private const string Url = "cloudinary://1234:abcd@demo";
    private const string ResourceJson = "{\"public_id\":\"clublibertador/n2a/promotions/p-1\",\"format\":\"jpg\",\"bytes\":250000,\"width\":1600,\"height\":900}";
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1767268800);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Sign_FollowsCloudinarysSignatureExample() =>
        Assert.Equal(
            "bfd09f95f331f558cbd1320e67aa8d488770583e",
            Storage(new Stub(_ => new HttpResponseMessage(HttpStatusCode.OK))).Sign(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["timestamp"] = "1315060510",
                ["public_id"] = "sample_image",
                ["eager"] = "w_400,h_300,c_pad|w_260,h_200,c_crop",
            }));

    [Fact]
    public void Ticket_SignsPublicIdTimestampFormatsAndNoOverwrite()
    {
        var storage = Storage(new Stub(_ => new HttpResponseMessage(HttpStatusCode.OK)));

        var ticket = storage.CreateUploadTicket("clublibertador/n2a/promotions/p-1", Now);

        Assert.Equal(("https://api.cloudinary.com/v1_1/demo/image/upload", Now.AddMinutes(10)), (ticket.UploadUrl, ticket.ExpiresAt));
        Assert.Equal(
            ["allowed_formats", "api_key", "overwrite", "public_id", "signature", "timestamp"],
            ticket.Fields.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(("1234", "1767268800", "jpg,png,webp"), (ticket.Fields["api_key"], ticket.Fields["timestamp"], ticket.Fields["allowed_formats"]));
        Assert.Equal(
            storage.Sign(new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["allowed_formats"] = "jpg,png,webp",
                ["overwrite"] = "false",
                ["public_id"] = "clublibertador/n2a/promotions/p-1",
                ["timestamp"] = "1767268800",
            }),
            ticket.Fields["signature"]);
        Assert.Equal("clublibertador/n2a", storage.Folder);
    }

    [Fact]
    public async Task Find_ReadsTheResourceFromTheAdminApi()
    {
        var stub = new Stub(_ => Json(HttpStatusCode.OK, ResourceJson));

        var image = await Storage(stub).FindAsync("clublibertador/n2a/promotions/p-1", Ct);

        Assert.Equal(new StoredImage("clublibertador/n2a/promotions/p-1", "jpg", 250_000, 1600, 900), image);
        var request = Assert.Single(stub.Requests);
        Assert.Equal((HttpMethod.Get, "/v1_1/demo/resources/image/upload/clublibertador/n2a/promotions/p-1"), (request.Method, request.Path));
        Assert.Equal($"Basic {Convert.ToBase64String(Encoding.UTF8.GetBytes("1234:abcd"))}", request.Authorization);
    }

    [Fact]
    public async Task Find_NotFound_ReturnsNull() =>
        Assert.Null(await Storage(new Stub(_ => new HttpResponseMessage(HttpStatusCode.NotFound))).FindAsync("missing", Ct));

    [Fact]
    public async Task Find_JpegFormat_IsJpg() =>
        Assert.Equal("jpg", (await Storage(new Stub(_ => Json(HttpStatusCode.OK, ResourceJson.Replace("\"jpg\"", "\"jpeg\"", StringComparison.Ordinal)))).FindAsync("x", Ct))!.Format);

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "{}")]
    [InlineData(HttpStatusCode.Unauthorized, "{}")]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.OK, "{\"public_id\":\"x\"}")]
    [InlineData(HttpStatusCode.OK, "null")]
    public async Task Find_FailureOrMalformedBody_Throws503(HttpStatusCode status, string body)
    {
        var exception = await Assert.ThrowsAsync<DependencyUnavailableException>(() => Storage(new Stub(_ => Json(status, body))).FindAsync("x", Ct));

        Assert.Equal(MediaErrorCodes.Unavailable, exception.Code);
    }

    [Fact]
    public async Task NetworkFailureOrTimeout_Throws503()
    {
        var failing = Storage(new Stub(_ => throw new HttpRequestException("connection refused")));
        var slow = Storage(
            new Stub(async (_, cancellationToken) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }),
            TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAsync<DependencyUnavailableException>(() => failing.FindAsync("x", Ct));
        await Assert.ThrowsAsync<DependencyUnavailableException>(() => slow.FindAsync("x", Ct));
    }

    [Fact]
    public async Task Delete_PostsASignedDestroy()
    {
        var stub = new Stub(_ => Json(HttpStatusCode.OK, "{\"result\":\"not found\"}"));

        await Storage(stub).DeleteAsync("clublibertador/n2a/promotions/p-1", Ct);

        var request = Assert.Single(stub.Requests);
        Assert.Equal((HttpMethod.Post, "/v1_1/demo/image/destroy"), (request.Method, request.Path));
        var form = request.Body!.Split('&').Select(pair => pair.Split('=')).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]), StringComparer.Ordinal);
        Assert.Equal(("clublibertador/n2a/promotions/p-1", "true", "1234", "1767268800"), (form["public_id"], form["invalidate"], form["api_key"], form["timestamp"]));
        Assert.Equal(40, form["signature"].Length);
    }

    [Fact]
    public async Task Upload_PostsTheFileSigned_AndReturnsTheImage()
    {
        var stub = new Stub(_ => Json(HttpStatusCode.OK, ResourceJson));

        var image = await Storage(stub).UploadAsync("clublibertador/n2a/promotions/p-1", new byte[] { 1, 2, 3 }, Ct);

        Assert.Equal((1600, 900), (image.Width, image.Height));
        var request = Assert.Single(stub.Requests);
        Assert.Equal((HttpMethod.Post, "/v1_1/demo/image/upload"), (request.Method, request.Path));
        Assert.Contains("name=public_id", request.Body, StringComparison.Ordinal);
        Assert.Contains("name=signature", request.Body, StringComparison.Ordinal);
        Assert.Contains("name=file", request.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Upload_EmptyBody_Throws503() =>
        await Assert.ThrowsAsync<DependencyUnavailableException>(() => Storage(new Stub(_ => new HttpResponseMessage(HttpStatusCode.NotFound))).UploadAsync("x", new byte[] { 1 }, Ct));

    [Fact]
    public void DeliveryUrl_UsesAutoFormatQualityAndWidth() =>
        Assert.Equal(
            "https://res.cloudinary.com/demo/image/upload/f_auto,q_auto,w_600/clublibertador/n2a/promotions/p%201",
            Storage(new Stub(_ => new HttpResponseMessage(HttpStatusCode.OK))).DeliveryUrl("clublibertador/n2a/promotions/p 1", 600));

    [Fact]
    public async Task RegisteredClient_FailedPost_IsNotRetried()
    {
        var stub = new Stub(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["CLOUDINARY_URL"] = Url }).Build();
        var environment = Substitute.For<IHostEnvironment>();
        environment.ContentRootPath.Returns(AppContext.BaseDirectory);
        var services = new ServiceCollection().AddLogging().AddHttpContextAccessor().AddTransient<CorrelationIdHandler>().AddSingleton(TimeProvider.System);
        services.AddClubMedia(configuration, environment);
        services.AddHttpClient(CloudinaryImageStorage.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => stub);
        await using var provider = services.BuildServiceProvider();

        await Assert.ThrowsAsync<DependencyUnavailableException>(() => provider.GetRequiredService<IImageStorage>().DeleteAsync("x", Ct));

        var request = Assert.Single(stub.Requests);
        Assert.Equal(("api.cloudinary.com", "/v1_1/demo/image/destroy"), (request.Host, request.Path));
    }

    [Fact]
    public void Registration_LocalMode_UsesTheDisk()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Media:Mode"] = "Local" }).Build();
        var environment = Substitute.For<IHostEnvironment>();
        environment.ContentRootPath.Returns(AppContext.BaseDirectory);
        var services = new ServiceCollection().AddSingleton(TimeProvider.System);

        services.AddClubMedia(configuration, environment);
        using var provider = services.BuildServiceProvider();

        var storage = Assert.IsType<LocalImageStorage>(provider.GetRequiredService<IImageStorage>());
        Assert.Equal(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../.local-media")), storage.Root);
    }

    private static CloudinaryImageStorage Storage(Stub stub, TimeSpan? timeout = null) => new(
        new Factory(stub, timeout ?? TimeSpan.FromSeconds(10)),
        Options.Create(new MediaOptions { CloudinaryUrl = Url, Environment = "n2a" }),
        new FakeTimeProvider(Now),
        NullLogger<CloudinaryImageStorage>.Instance);

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class Factory(Stub stub, TimeSpan timeout) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) =>
            new(stub, disposeHandler: false) { BaseAddress = new Uri("https://api.cloudinary.com/v1_1/demo/"), Timeout = timeout };
    }
}
