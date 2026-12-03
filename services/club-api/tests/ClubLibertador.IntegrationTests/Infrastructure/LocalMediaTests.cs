using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Media;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.IntegrationTests.Support;
using MongoDB.Driver;
using static ClubLibertador.IntegrationTests.Support.PromotionsData;

namespace ClubLibertador.IntegrationTests.Infrastructure;

/// <summary>The local image storage (<c>Media:Mode = Local</c>, DEC-010): the same ticket → direct upload → confirm flow as Cloudinary.</summary>
public sealed class LocalMediaTests(DevAuthApiFactory factory) : IClassFixture<DevAuthApiFactory>
{
    private static readonly Uri Upload = new(LocalImageStorage.UploadPath, UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task UploadThenConfirm_ServesTheImageAnonymouslyWithItsContentType()
    {
        var client = await OwnerWithPromotionAsync();
        var ticket = await TicketAsync(client);
        var image = PlaceholderImage.Png("Panadería", (0x1E, 0x5A, 0x8C));
        Assert.Equal(LocalImageStorage.UploadPath, ticket.UploadUrl);

        var uploaded = await client.PostAsync(Upload, Form(ticket.Fields, image, "foto.png"), Ct);

        Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
        var result = await uploaded.Content.ReadFromJsonAsync<LocalUploadResult>(Ct);
        Assert.Equal((ticket.Fields["public_id"], "png", 1200, 675), (result!.PublicId, result.Format, result.Width, result.Height));
        var confirmed = await client.PutAsJsonAsync(new Uri(PromotionsEndpoints.ImagePath, UriKind.Relative), new { storageId = result.PublicId }, Ct);
        var imageUrl = (await ApiJson.ContentAsync<PromotionImageResponse>(confirmed)).ImageUrl;
        Assert.Equal($"/api/dev/media/{result.PublicId}", imageUrl);

        var served = await factory.CreateClient().GetAsync(new Uri(imageUrl, UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, served.StatusCode);
        Assert.Equal("image/png", served.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(served.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal(image, await served.Content.ReadAsByteArrayAsync(Ct));
        Assert.True(File.Exists(Path.Combine([factory.LocalMediaRoot, .. result.PublicId.Split('/')]) + ".png"));
    }

    [Fact]
    public async Task Upload_BadTicket_Returns404()
    {
        var client = await OwnerWithPromotionAsync();
        var fields = new Dictionary<string, string>((await TicketAsync(client)).Fields) { ["signature"] = new string('0', 64) };

        var response = await client.PostAsync(Upload, Form(fields, PlaceholderImage.Png("A", (1, 2, 3)), "a.png"), Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.NotFound, MediaErrorCodes.TicketNotFound);
    }

    [Fact]
    public async Task Upload_NotAnImageOrNoFile_Returns400()
    {
        var client = await OwnerWithPromotionAsync();
        var ticket = await TicketAsync(client);

        var disguised = await client.PostAsync(Upload, Form(ticket.Fields, Encoding.UTF8.GetBytes("<svg onload=alert(1)>"), "foto.png"), Ct);
        var noFile = await client.PostAsync(Upload, Form(ticket.Fields, null, null), Ct);
        var json = await client.PostAsJsonAsync(Upload, new { file = "x" }, Ct);

        await HttpAssert.ErrorAsync(disguised, HttpStatusCode.BadRequest, MediaErrorCodes.InvalidImage);
        await HttpAssert.ErrorAsync(noFile, HttpStatusCode.BadRequest, MediaErrorCodes.InvalidImage);
        await HttpAssert.ErrorAsync(json, HttpStatusCode.BadRequest, MediaErrorCodes.InvalidImage);
    }

    [Fact]
    public async Task Upload_TooLarge_Returns413()
    {
        var client = await OwnerWithPromotionAsync();
        var ticket = await TicketAsync(client);
        var oversized = new byte[ImageRules.MaxBytes + 1];
        PlaceholderImage.Png("A", (1, 2, 3)).CopyTo(oversized, 0);

        var file = await client.PostAsync(Upload, Form(ticket.Fields, oversized, "big.png"), Ct);
        var body = await client.PostAsync(Upload, Form(ticket.Fields, new byte[LocalMediaEndpoints.MaxUploadBytes], "huge.png"), Ct);

        await HttpAssert.ErrorAsync(file, HttpStatusCode.RequestEntityTooLarge, ErrorCodes.PayloadTooLarge);
        await HttpAssert.ErrorAsync(body, HttpStatusCode.RequestEntityTooLarge, ErrorCodes.PayloadTooLarge);
    }

    [Fact]
    public async Task Upload_AnonymousOrWithoutBusinessPlan_IsRejected()
    {
        var ticket = await TicketAsync(await OwnerWithPromotionAsync());
        var customer = await factory.SignUpAsync();

        var anonymous = await factory.CreateClient().PostAsync(Upload, Form(ticket.Fields, PlaceholderImage.Png("A", (1, 2, 3)), "a.png"), Ct);
        var forbidden = await customer.PostAsync(Upload, Form(ticket.Fields, PlaceholderImage.Png("A", (1, 2, 3)), "a.png"), Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task OtherUploadRoutes_KeepAcceptingJsonOnly()
    {
        var client = await OwnerWithPromotionAsync();

        var response = await client.PostAsync(new Uri(PromotionsEndpoints.ImageUploadsPath, UriKind.Relative), Form(new Dictionary<string, string>(), [1], "a.png"), Ct);

        await HttpAssert.ErrorAsync(response, HttpStatusCode.UnsupportedMediaType, ErrorCodes.UnsupportedMediaType);
    }

    [Theory]
    [InlineData("clublibertador/local/promotions/missing")]
    [InlineData("..%2F..%2Fappsettings")]
    [InlineData("clublibertador/local/x.png")]
    public async Task Get_UnknownOrOutsideTheStorage_Returns404(string storageId)
    {
        var response = await factory.CreateClient().GetAsync(new Uri($"/api/dev/media/{storageId}", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private async Task<HttpClient> OwnerWithPromotionAsync()
    {
        var client = await factory.SignUpAsync();
        var me = await ApiJson.ContentAsync<MeResponse>(await client.GetAsync(new Uri("/api/v1/users/me", UriKind.Relative), Ct));
        await factory.Members().UpdateOneAsync(
            m => m.PublicId == me.Id,
            Builders<MemberDocument>.Update.Set(m => m.Subscription, new SubscriptionState { Status = SubscriptionStatus.Active, Plan = PlanCode.Business }),
            cancellationToken: Ct);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(Businesses, BusinessRequest("Panadería Local"), Ct)).StatusCode);
        Assert.Equal(
            HttpStatusCode.Created,
            (await client.PostAsJsonAsync(Promotion, new { title = "Promo local", description = "d", expiresAt = DateTimeOffset.UtcNow.AddDays(10) }, Ct)).StatusCode);
        return client;
    }

    private static async Task<UploadTicket> TicketAsync(HttpClient client)
    {
        var response = await client.PostAsync(new Uri(PromotionsEndpoints.ImageUploadsPath, UriKind.Relative), null, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ApiJson.ContentAsync<UploadTicket>(response);
    }

    private static MultipartFormDataContent Form(IReadOnlyDictionary<string, string> fields, byte[]? file, string? fileName)
    {
        var form = new MultipartFormDataContent();
        foreach (var (name, value) in fields)
        {
            form.Add(new StringContent(value), name);
        }

        if (file is not null)
        {
            var content = new ByteArrayContent(file);
            content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(content, "file", fileName!);
        }

        return form;
    }
}
