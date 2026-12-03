using System.Text.Json.Serialization;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.RateLimiting;

namespace ClubLibertador.Api.Infrastructure.Media;

/// <summary>What the local upload answers: the fields of Cloudinary's upload response the web reads.</summary>
public sealed record LocalUploadResult(
    [property: JsonPropertyName("public_id")] string PublicId,
    [property: JsonPropertyName("format")] string Format,
    [property: JsonPropertyName("width")] int Width,
    [property: JsonPropertyName("height")] int Height,
    [property: JsonPropertyName("bytes")] long Bytes,
    [property: JsonPropertyName("secure_url")] string SecureUrl);

/// <summary>
/// The local image storage's routes (<c>Media:Mode = Local</c>, Development only; excluded from the OpenAPI contract): the browser posts
/// the ticket's fields and the file like it would to Cloudinary, and <c>&lt;img&gt;</c> tags read the files anonymously.
/// </summary>
internal static class LocalMediaEndpoints
{
    public const string FilePattern = LocalImageStorage.DeliveryPrefix + "{**storageId}";

    /// <summary>The file (5 MB) plus the form fields and multipart framing.</summary>
    public const long MaxUploadBytes = 6 * 1024 * 1024;

    public static IEndpointRouteBuilder MapLocalMediaEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(LocalImageStorage.UploadPath, UploadAsync)
            .WithTags("Local media")
            .WithName("devUploadMedia")
            .ExcludeFromDescription()
            .RequireAuthorization(Policies.Business)
            .AcceptsMultipartUpload(MaxUploadBytes);

        app.MapGet(FilePattern, Get)
            .WithTags("Local media")
            .WithName("devGetMedia")
            .ExcludeFromDescription()
            .AllowAnonymous()
            .RequireRateLimit(RateLimitPolicies.Default);
        return app;
    }

    private static async Task<IResult> UploadAsync(HttpRequest request, LocalImageStorage storage, CancellationToken cancellationToken)
    {
        if (!request.HasFormContentType)
        {
            throw InvalidImage();
        }

        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(cancellationToken);
        }
        catch (InvalidDataException)
        {
            throw InvalidImage();
        }

        var storageId = form["public_id"].ToString();
        if (!storage.IsValidTicket(storageId, form["timestamp"].ToString(), form["signature"].ToString()))
        {
            throw new NotFoundException(MediaErrorCodes.TicketNotFound, "The upload ticket doesn't exist or expired.");
        }

        if (form.Files.GetFile("file") is not { } file)
        {
            throw InvalidImage();
        }

        if (file.Length > ImageRules.MaxBytes)
        {
            return TypedResults.Json(
                ApiErrors.Single(ErrorCodes.PayloadTooLarge, "The image is larger than 5 MB."), statusCode: StatusCodes.Status413PayloadTooLarge);
        }

        using var content = new MemoryStream((int)file.Length);
        await file.CopyToAsync(content, cancellationToken);
        if (ImageHeader.Read(content.GetBuffer().AsSpan(0, (int)content.Length)) is null)
        {
            throw InvalidImage();
        }

        var stored = await storage.UploadAsync(storageId, content.ToArray(), cancellationToken);
        return TypedResults.Ok(new LocalUploadResult(
            stored.StorageId, stored.Format, stored.Width, stored.Height, stored.Bytes, storage.DeliveryUrl(stored.StorageId, stored.Width)));
    }

    private static IResult Get(string storageId, LocalImageStorage storage, HttpResponse response)
    {
        if (storage.Open(storageId) is not { } file)
        {
            return TypedResults.NotFound(ApiErrors.Single(ErrorCodes.NotFound, "The resource was not found."));
        }

        // Each upload gets a new storage id, so a file never changes.
        response.Headers.CacheControl = "public, max-age=31536000, immutable";
        response.Headers.XContentTypeOptions = "nosniff";
        return TypedResults.PhysicalFile(file.Path, file.ContentType);
    }

    private static BadRequestException InvalidImage() =>
        new(MediaErrorCodes.InvalidImage, "Upload a JPEG, PNG or WebP image as the multipart field \"file\".");
}
