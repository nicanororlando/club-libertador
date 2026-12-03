using ClubLibertador.Api.Common;

namespace ClubLibertador.Api.Infrastructure.Media;

/// <summary>
/// Where the browser uploads an image directly (spec 14): a multipart <c>POST</c> of <see cref="Fields"/> plus the file as <c>file</c> to
/// <see cref="UploadUrl"/>, before <see cref="ExpiresAt"/>. The storage id is <c>fields.public_id</c>.
/// </summary>
public sealed record UploadTicket(string UploadUrl, IReadOnlyDictionary<string, string> Fields, DateTimeOffset ExpiresAt);

/// <summary>An image as the storage holds it: <see cref="Format"/> is <c>jpg</c>, <c>png</c> or <c>webp</c>.</summary>
public sealed record StoredImage(string StorageId, string Format, long Bytes, int Width, int Height);

/// <summary>
/// Image storage (spec 14): Cloudinary (<see cref="CloudinaryImageStorage"/>, <c>CLOUDINARY_URL</c>) or, locally, the disk
/// (<see cref="LocalImageStorage"/>, <c>Media:Mode = Local</c>, Development only; DEC-010). Failures throw 503
/// <c>image_storage_unavailable</c>.
/// </summary>
public interface IImageStorage
{
    /// <summary>The environment's folder (<c>clublibertador/{env}</c>), the prefix of every storage id.</summary>
    string Folder { get; }

    /// <summary>A signed ticket to upload one image as <paramref name="storageId"/> (single use is the caller's job).</summary>
    UploadTicket CreateUploadTicket(string storageId, DateTimeOffset now);

    /// <summary>The uploaded image, or <c>null</c> when nothing was uploaded as <paramref name="storageId"/>.</summary>
    Task<StoredImage?> FindAsync(string storageId, CancellationToken cancellationToken);

    /// <summary>Deletes the image; deleting a missing one succeeds.</summary>
    Task DeleteAsync(string storageId, CancellationToken cancellationToken);

    /// <summary>Uploads an image from the server (the seed's sample images).</summary>
    Task<StoredImage> UploadAsync(string storageId, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    /// <summary>The delivery URL at <paramref name="width"/> pixels (Cloudinary <c>f_auto,q_auto,w_{width}</c>).</summary>
    string DeliveryUrl(string storageId, int width);
}

/// <summary>What a promotion image must be (spec 14).</summary>
public static class ImageRules
{
    public const long MaxBytes = 5 * 1024 * 1024;
    public const int MinWidth = 800;
    public const double AspectRatio = 16d / 9d;
    public const double AspectTolerance = 0.02;
    public const int CardWidth = 600;
    public const int DetailWidth = 1200;
    public const string AllowedFormats = "jpg,png,webp";
    public static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(10);

    public static bool IsAllowedFormat(string? format) => format is "jpg" or "png" or "webp";

    /// <summary>jpg/png/webp, at most 5 MB, at least 800 px wide, 16:9 within 2%.</summary>
    public static bool IsAcceptable(StoredImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return IsAllowedFormat(image.Format)
            && image.Bytes is > 0 and <= MaxBytes
            && image.Width >= MinWidth
            && image.Height > 0
            && Math.Abs(((double)image.Width / image.Height / AspectRatio) - 1) <= AspectTolerance;
    }
}

public static class MediaErrorCodes
{
    public const string Unavailable = "image_storage_unavailable";
    public const string InvalidImage = "invalid_image";
    public const string TicketNotFound = "upload_ticket_not_found";

    public static DependencyUnavailableException StorageUnavailable() =>
        new(Unavailable, "The image storage is unavailable. Try again in a few minutes.");
}
