using ClubLibertador.Api.Common;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Net.Http.Headers;

namespace ClubLibertador.Api.Infrastructure.Http;

/// <summary>
/// Rejects bodies over 1 MB, or over the route's <see cref="IRequestSizeLimitMetadata"/> (413), and non-JSON bodies (415)
/// before authentication runs. Only a route marked with <see cref="MultipartUploadMetadata"/> accepts <c>multipart/form-data</c> and a
/// larger body.
/// </summary>
internal sealed class RequestGuardMiddleware(RequestDelegate next)
{
    public const long MaxBodyBytes = 1024 * 1024;

    public async Task InvokeAsync(HttpContext context)
    {
        var request = context.Request;
        var metadata = context.GetEndpoint()?.Metadata;
        var upload = metadata?.GetMetadata<MultipartUploadMetadata>();
        var limit = upload?.MaxBytes ?? Math.Min(metadata?.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize ?? MaxBodyBytes, MaxBodyBytes);
        if (request.ContentLength > limit)
        {
            await ApiErrors.WriteAsync(
                context,
                StatusCodes.Status413PayloadTooLarge,
                ApiErrors.Single(ErrorCodes.PayloadTooLarge, "The request body is too large."));
            return;
        }

        if (HasBody(context) && !IsJson(request.ContentType) && !(upload is not null && IsMultipart(request.ContentType)))
        {
            await ApiErrors.WriteAsync(
                context,
                StatusCodes.Status415UnsupportedMediaType,
                ApiErrors.Single(ErrorCodes.UnsupportedMediaType, "Only application/json request bodies are supported."));
            return;
        }

        await next(context);
    }

    private static bool HasBody(HttpContext context) =>
        context.Request.ContentLength > 0
        || (context.Request.ContentLength is null && context.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == true);

    internal static bool IsJson(string? contentType) =>
        MediaTypeHeaderValue.TryParse(contentType, out var mediaType)
        && mediaType.MediaType.HasValue
        && (mediaType.MediaType.Equals("application/json", StringComparison.OrdinalIgnoreCase)
            || mediaType.MediaType.Value.EndsWith("+json", StringComparison.OrdinalIgnoreCase));

    internal static bool IsMultipart(string? contentType) =>
        MediaTypeHeaderValue.TryParse(contentType, out var mediaType)
        && mediaType.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase);
}

/// <summary>A route's body limit below the global 1 MB, enforced by <see cref="RequestGuardMiddleware"/> and by Kestrel for streamed bodies.</summary>
public sealed record RequestBodyLimitMetadata(long? MaxRequestBodySize) : IRequestSizeLimitMetadata;

/// <summary>A route that accepts a <c>multipart/form-data</c> upload of up to <see cref="MaxBytes"/> (above the global 1 MB).</summary>
public sealed record MultipartUploadMetadata(long MaxBytes) : IRequestSizeLimitMetadata
{
    public long? MaxRequestBodySize => MaxBytes;
}

public static class RequestBodyLimitEndpointExtensions
{
    public static TBuilder AcceptsMultipartUpload<TBuilder>(this TBuilder builder, long maxBytes)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new MultipartUploadMetadata(maxBytes));

    public static TBuilder WithRequestBodyLimit<TBuilder>(this TBuilder builder, long maxBytes)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new RequestBodyLimitMetadata(maxBytes));
}
