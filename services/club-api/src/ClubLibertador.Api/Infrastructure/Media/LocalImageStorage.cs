using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ClubLibertador.Api.Infrastructure.Media;

/// <summary>
/// The local image storage (<c>Media:Mode = Local</c>, Development only; DEC-010): files under <c>services/club-api/.local-media</c>
/// (git-ignored), uploaded through <c>POST /api/dev/media/upload</c> with a ticket signed by a per-process key (HMAC-SHA256 of
/// <c>public_id</c> and <c>timestamp</c>, like Cloudinary's) and served by <c>GET /api/dev/media/{storageId}</c>.
/// </summary>
internal sealed partial class LocalImageStorage(string root, string folder, TimeProvider timeProvider) : IImageStorage
{
    public const string UploadPath = "/api/dev/media/upload";
    public const string DeliveryPrefix = "/api/dev/media/";

    private static readonly string[] Extensions = ["jpg", "png", "webp"];

    private readonly byte[] _signingKey = RandomNumberGenerator.GetBytes(32);

    public string Root { get; } = root;

    public string Folder { get; } = folder;

    public UploadTicket CreateUploadTicket(string storageId, DateTimeOffset now)
    {
        var timestamp = now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["allowed_formats"] = ImageRules.AllowedFormats,
            ["public_id"] = storageId,
            ["timestamp"] = timestamp,
            ["signature"] = Sign(storageId, timestamp),
        };
        return new UploadTicket(UploadPath, fields, now + ImageRules.TicketLifetime);
    }

    /// <summary>The ticket's fields are this process's signature for <paramref name="storageId"/>, issued less than 10 minutes ago.</summary>
    public bool IsValidTicket(string? storageId, string? timestamp, string? signature)
    {
        if (!IsValidId(storageId)
            || !long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            || string.IsNullOrEmpty(signature))
        {
            return false;
        }

        var age = timeProvider.GetUtcNow() - DateTimeOffset.FromUnixTimeSeconds(seconds);
        return age >= TimeSpan.Zero && age <= ImageRules.TicketLifetime
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Sign(storageId!, timestamp!)), Encoding.ASCII.GetBytes(signature));
    }

    public async Task<StoredImage?> FindAsync(string storageId, CancellationToken cancellationToken)
    {
        if (FindFile(storageId) is not { } path)
        {
            return null;
        }

        var content = await File.ReadAllBytesAsync(path, cancellationToken);
        var info = ImageHeader.Read(content);
        return info is null ? null : new StoredImage(storageId, info.Format, content.LongLength, info.Width, info.Height);
    }

    public Task DeleteAsync(string storageId, CancellationToken cancellationToken)
    {
        if (FindFile(storageId) is { } path)
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    public async Task<StoredImage> UploadAsync(string storageId, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        var info = ImageHeader.Read(content.Span) ?? throw new ArgumentException("The content isn't a JPEG, PNG or WebP image.", nameof(content));
        var path = PathFor(storageId, info.Format) ?? throw new ArgumentException("Invalid storage id.", nameof(storageId));
        await DeleteAsync(storageId, cancellationToken);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, content, cancellationToken);
        return new StoredImage(storageId, info.Format, content.Length, info.Width, info.Height);
    }

    public string DeliveryUrl(string storageId, int width) => DeliveryPrefix + storageId;

    /// <summary>The stored file and its content type, or <c>null</c>.</summary>
    public (string Path, string ContentType)? Open(string storageId) =>
        FindFile(storageId) is { } path ? (path, new ImageInfo(System.IO.Path.GetExtension(path)[1..], 1, 1).ContentType) : null;

    /// <summary>Folders and names of letters, digits, <c>_</c> and <c>-</c>, like the ids this API issues; never <c>..</c> or a rooted path.</summary>
    public static bool IsValidId(string? storageId) => storageId is { Length: > 0 and <= 200 } && StorageIdPattern().IsMatch(storageId);

    private string? FindFile(string storageId) =>
        Extensions.Select(extension => PathFor(storageId, extension)).FirstOrDefault(path => path is not null && File.Exists(path));

    private string? PathFor(string storageId, string extension)
    {
        if (!IsValidId(storageId))
        {
            return null;
        }

        var path = System.IO.Path.GetFullPath(System.IO.Path.Combine([Root, .. storageId.Split('/')]) + "." + extension);
        return path.StartsWith(System.IO.Path.TrimEndingDirectorySeparator(Root) + System.IO.Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? path
            : null;
    }

    private string Sign(string storageId, string timestamp) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(_signingKey, Encoding.UTF8.GetBytes($"{storageId}|{timestamp}")));

    [GeneratedRegex("^[A-Za-z0-9_-]+(/[A-Za-z0-9_-]+)*$")]
    private static partial Regex StorageIdPattern();
}
