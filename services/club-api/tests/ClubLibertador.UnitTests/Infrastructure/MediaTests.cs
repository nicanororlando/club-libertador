using System.Buffers.Binary;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.Media;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

namespace ClubLibertador.UnitTests.Infrastructure;

public sealed class ImageHeaderTests
{
    [Fact]
    public void Png_ReadsTheSize() => Assert.Equal(new ImageInfo("png", 1200, 675), ImageHeader.Read(PlaceholderImage.Png("P", (1, 2, 3))));

    [Fact]
    public void Jpeg_SkipsSegmentsUntilTheFrameHeader()
    {
        byte[] jpeg =
        [
            0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x4A, 0x46, 0xFF, 0xFF, 0xC2, 0x00, 0x11, 0x08, 0x02, 0xA3, 0x04, 0xB0, 0x03, 0x01, 0x22, 0x00,
        ];

        Assert.Equal(new ImageInfo("jpg", 1200, 675), ImageHeader.Read(jpeg));
    }

    [Fact]
    public void WebP_ReadsLossyLosslessAndExtended()
    {
        var lossy = WebP("VP8 ");
        lossy[23] = 0x9D;
        lossy[24] = 0x01;
        lossy[25] = 0x2A;
        BinaryPrimitives.WriteUInt16LittleEndian(lossy.AsSpan(26), 1200);
        BinaryPrimitives.WriteUInt16LittleEndian(lossy.AsSpan(28), 675);
        var lossless = WebP("VP8L");
        lossless[20] = 0x2F;
        BinaryPrimitives.WriteUInt32LittleEndian(lossless.AsSpan(21), 1199u | (674u << 14));
        var extended = WebP("VP8X");
        extended[24] = 1199 & 0xFF;
        extended[25] = 1199 >> 8;
        extended[27] = 674 & 0xFF;
        extended[28] = 674 >> 8;

        Assert.All([lossy, lossless, extended], data => Assert.Equal(new ImageInfo("webp", 1200, 675), ImageHeader.Read(data)));
    }

    [Theory]
    [InlineData("<svg onload=alert(1)>")]
    [InlineData("GIF89a..........................")]
    [InlineData("")]
    public void OtherContent_IsNotAnImage(string content) => Assert.Null(ImageHeader.Read(System.Text.Encoding.ASCII.GetBytes(content)));

    [Fact]
    public void TruncatedOrZeroSized_IsNotAnImage()
    {
        Assert.Null(ImageHeader.Read(PlaceholderImage.Png("P", (1, 2, 3)).AsSpan(0, 20)));
        Assert.Null(ImageHeader.Read(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 }));
        Assert.Null(ImageHeader.Read(WebP("VP8 ")));
        Assert.Null(ImageHeader.Read(WebP("ABCD")));
    }

    [Theory]
    [InlineData("jpg", "image/jpeg")]
    [InlineData("png", "image/png")]
    [InlineData("webp", "image/webp")]
    public void ContentType_FollowsTheFormat(string format, string contentType) => Assert.Equal(contentType, new ImageInfo(format, 1, 1).ContentType);

    private static byte[] WebP(string chunk)
    {
        var data = new byte[30];
        "RIFF"u8.CopyTo(data);
        "WEBP"u8.CopyTo(data.AsSpan(8));
        System.Text.Encoding.ASCII.GetBytes(chunk).CopyTo(data, 12);
        return data;
    }
}

public sealed class ImageRulesTests
{
    [Theory]
    [InlineData("jpg", 1600, 900, 250_000, true)]
    [InlineData("webp", 800, 450, 1, true)]
    [InlineData("png", 1600, 917, 1, true)]
    [InlineData("png", 1600, 920, 1, false)]
    [InlineData("jpg", 799, 449, 1, false)]
    [InlineData("gif", 1600, 900, 1, false)]
    [InlineData("jpg", 1600, 900, 5 * 1024 * 1024, true)]
    [InlineData("jpg", 1600, 900, (5 * 1024 * 1024) + 1, false)]
    [InlineData("jpg", 1600, 0, 1, false)]
    public void IsAcceptable_JpgPngWebp_UpTo5Mb_AtLeast800Wide_16By9(string format, int width, int height, long bytes, bool acceptable) =>
        Assert.Equal(acceptable, ImageRules.IsAcceptable(new StoredImage("id", format, bytes, width, height)));
}

public sealed class PlaceholderImageTests
{
    [Fact]
    public void Png_DrawsTheInitialInWhiteOnTheColor()
    {
        var png = PlaceholderImage.Png("ñandú", (0x10, 0x20, 0x30));

        Assert.Equal(new ImageInfo("png", PlaceholderImage.Width, PlaceholderImage.Height), ImageHeader.Read(png));
        Assert.NotEqual(png, PlaceholderImage.Png("Z", (0x10, 0x20, 0x30)));
        Assert.True(png.Length < 50_000);
    }

    [Fact]
    public void Png_WithoutALetter_IsJustTheColor() => Assert.Equal(PlaceholderImage.Png("1", (5, 5, 5)), PlaceholderImage.Png(string.Empty, (5, 5, 5)));
}

public sealed class LocalImageStorageTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 5, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly string _root = Path.Combine(AppContext.BaseDirectory, "local-media-unit", Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _time = new(Now);
    private readonly LocalImageStorage _storage;

    public LocalImageStorageTests() => _storage = new LocalImageStorage(_root, "clublibertador/local", _time);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Ticket_IsSignedForItsIdForTenMinutes()
    {
        var ticket = _storage.CreateUploadTicket("clublibertador/local/promotions/p-1", Now);
        var fields = ticket.Fields;

        Assert.Equal((LocalImageStorage.UploadPath, Now.AddMinutes(10)), (ticket.UploadUrl, ticket.ExpiresAt));
        Assert.True(_storage.IsValidTicket(fields["public_id"], fields["timestamp"], fields["signature"]));
        Assert.False(_storage.IsValidTicket("clublibertador/local/promotions/p-2", fields["timestamp"], fields["signature"]));
        Assert.False(_storage.IsValidTicket(fields["public_id"], fields["timestamp"], "0" + fields["signature"][1..]));
        Assert.False(_storage.IsValidTicket(fields["public_id"], "abc", fields["signature"]));
        Assert.False(new LocalImageStorage(_root, "f", _time).IsValidTicket(fields["public_id"], fields["timestamp"], fields["signature"]));
        _time.Advance(TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(1));
        Assert.False(_storage.IsValidTicket(fields["public_id"], fields["timestamp"], fields["signature"]));
    }

    [Fact]
    public async Task UploadFindDelete_RoundTrip()
    {
        var png = PlaceholderImage.Png("A", (1, 2, 3));

        var stored = await _storage.UploadAsync("clublibertador/local/promotions/p-1", png, Ct);

        Assert.Equal(new StoredImage("clublibertador/local/promotions/p-1", "png", png.Length, 1200, 675), stored);
        Assert.Equal(stored, await _storage.FindAsync(stored.StorageId, Ct));
        Assert.Equal("image/png", _storage.Open(stored.StorageId)?.ContentType);
        Assert.Equal("/api/dev/media/clublibertador/local/promotions/p-1", _storage.DeliveryUrl(stored.StorageId, 600));
        await _storage.DeleteAsync(stored.StorageId, Ct);
        Assert.Null(await _storage.FindAsync(stored.StorageId, Ct));
        await _storage.DeleteAsync(stored.StorageId, Ct);
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("a/../../outside")]
    [InlineData("/rooted")]
    [InlineData("a//b")]
    [InlineData("a.b")]
    [InlineData("")]
    public async Task InvalidIds_AreNeverFiles(string storageId)
    {
        Assert.False(LocalImageStorage.IsValidId(storageId));
        Assert.Null(await _storage.FindAsync(storageId, Ct));
        Assert.Null(_storage.Open(storageId));
        await Assert.ThrowsAsync<ArgumentException>(() => _storage.UploadAsync(storageId, PlaceholderImage.Png("A", (1, 2, 3)), Ct));
    }

    [Fact]
    public async Task Upload_NotAnImage_Throws() =>
        await Assert.ThrowsAsync<ArgumentException>(() => _storage.UploadAsync("a", new byte[] { 1, 2, 3 }, Ct));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}

public sealed class MediaOptionsTests
{
    [Theory]
    [InlineData("Cloudinary", "cloudinary://key:secret@cloud", true)]
    [InlineData("Cloudinary", null, false)]
    [InlineData("Cloudinary", "cloudinary://key@cloud", false)]
    [InlineData("Cloudinary", "cloudinary://:secret@cloud", false)]
    [InlineData("Cloudinary", "https://key:secret@cloud", false)]
    [InlineData("Local", null, true)]
    [InlineData("Disk", "cloudinary://key:secret@cloud", false)]
    public void IsValid_CloudinaryNeedsItsUrl(string mode, string? url, bool valid) =>
        Assert.Equal(valid, MediaOptions.IsValid(new MediaOptions { Mode = mode, CloudinaryUrl = url }));

    [Fact]
    public void Configure_ReadsTheDeploymentVariables()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["CLOUDINARY_URL"] = "cloudinary://key:s%3Acret@n2a-cloud",
            ["DEPLOYMENT_ENVIRONMENT"] = " N2A ",
        }).Build();
        var options = new MediaOptions();

        MediaOptions.Configure(options, configuration);

        Assert.Equal(("Cloudinary", "clublibertador/n2a", false), (options.Mode, options.Folder, options.IsLocal));
        Assert.Equal(new CloudinaryAccount("key", "s:cret", "n2a-cloud"), CloudinaryAccount.ParseOrEmpty(options.CloudinaryUrl));
        Assert.Equal(string.Empty, CloudinaryAccount.ParseOrEmpty("nope").CloudName);
    }

    [Theory]
    [InlineData("multipart/form-data; boundary=x", true)]
    [InlineData("application/json", false)]
    [InlineData(null, false)]
    public void IsMultipart_AcceptsFormDataOnly(string? contentType, bool expected) =>
        Assert.Equal(expected, RequestGuardMiddleware.IsMultipart(contentType));
}
