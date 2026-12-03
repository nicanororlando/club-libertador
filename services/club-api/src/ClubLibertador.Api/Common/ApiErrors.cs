using System.Diagnostics.CodeAnalysis;

namespace ClubLibertador.Api.Common;

public sealed record ApiErrorResponse(IReadOnlyList<ApiError> Errors);

public sealed record ApiError(
    string Code,
    string Description,
    string? Field = null,
    IReadOnlyDictionary<string, object>? Detail = null);

public static class ApiErrors
{
    [SuppressMessage("Naming", "CA1720", Justification = "A single-error envelope; the shared helper name used by every stack.")]
    public static ApiErrorResponse Single(string code, string description, string? field = null) =>
        new([new ApiError(code, description, field)]);

    public static Task WriteAsync(HttpContext context, int statusCode, ApiErrorResponse body)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Response.StatusCode = statusCode;
        return context.Response.WriteAsJsonAsync(body, context.RequestAborted);
    }
}

public static class ErrorCodes
{
    public const string InvalidField = "invalid_field";
    public const string InvalidRequest = "invalid_request";
    public const string Unauthorized = "unauthorized";
    public const string Forbidden = "forbidden";
    public const string NotFound = "not_found";
    public const string OriginForbidden = "origin_forbidden";
    public const string OriginNotAllowed = "origin_not_allowed";
    public const string PayloadTooLarge = "payload_too_large";
    public const string UnsupportedMediaType = "unsupported_media_type";
    public const string RateLimited = "rate_limited";
    public const string DependencyUnavailable = "dependency_unavailable";
    public const string InternalError = "internal_error";
}

public static class ApiErrorEndpointExtensions
{
    /// <summary>Documents error statuses (with the error envelope) on a route or a whole route group.</summary>
    public static TBuilder ProducesErrors<TBuilder>(this TBuilder builder, params int[] statusCodes)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(statusCodes);
        foreach (var statusCode in statusCodes)
        {
            builder.WithMetadata(new ProducesResponseTypeMetadata(statusCode, typeof(ApiErrorResponse), ["application/json"]));
        }

        return builder;
    }
}
