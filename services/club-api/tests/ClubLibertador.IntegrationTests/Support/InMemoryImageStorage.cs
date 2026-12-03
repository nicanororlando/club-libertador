using System.Collections.Concurrent;
using ClubLibertador.Api.Infrastructure.Media;

namespace ClubLibertador.IntegrationTests.Support;

/// <summary>
/// Stands in for Cloudinary in tests (no test calls the real API): images in memory, put there by <see cref="Upload"/> as the browser would,
/// deletes recorded, and <see cref="Unavailable"/> to simulate an outage (503 <c>image_storage_unavailable</c>).
/// </summary>
internal sealed class InMemoryImageStorage : IImageStorage
{
    public const string UploadUrl = "https://api.cloudinary.test/v1_1/test-cloud/image/upload";

    public ConcurrentDictionary<string, StoredImage> Stored { get; } = new(StringComparer.Ordinal);

    public ConcurrentQueue<string> Deleted { get; } = new();

    public bool Unavailable { get; set; }

    public string Folder => "clublibertador/test";

    /// <summary>What the browser's direct upload would leave in the storage.</summary>
    public StoredImage Upload(string storageId, int width = 1600, int height = 900, string format = "jpg", long bytes = 250_000)
    {
        var image = new StoredImage(storageId, format, bytes, width, height);
        Stored[storageId] = image;
        return image;
    }

    public UploadTicket CreateUploadTicket(string storageId, DateTimeOffset now) =>
        new(UploadUrl, new Dictionary<string, string>(StringComparer.Ordinal) { ["public_id"] = storageId, ["signature"] = "test" }, now + ImageRules.TicketLifetime);

    public Task<StoredImage?> FindAsync(string storageId, CancellationToken cancellationToken)
    {
        ThrowIfUnavailable();
        return Task.FromResult(Stored.TryGetValue(storageId, out var image) ? image : null);
    }

    public Task DeleteAsync(string storageId, CancellationToken cancellationToken)
    {
        ThrowIfUnavailable();
        Stored.TryRemove(storageId, out _);
        Deleted.Enqueue(storageId);
        return Task.CompletedTask;
    }

    public Task<StoredImage> UploadAsync(string storageId, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        ThrowIfUnavailable();
        var info = ImageHeader.Read(content.Span) ?? throw new ArgumentException("Not an image.", nameof(content));
        return Task.FromResult(Upload(storageId, info.Width, info.Height, info.Format, content.Length));
    }

    public string DeliveryUrl(string storageId, int width) => $"https://res.cloudinary.test/w_{width}/{storageId}";

    private void ThrowIfUnavailable()
    {
        if (Unavailable)
        {
            throw MediaErrorCodes.StorageUnavailable();
        }
    }
}
