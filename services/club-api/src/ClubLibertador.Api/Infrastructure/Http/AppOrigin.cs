using ClubLibertador.Api.Common;
using Microsoft.Extensions.Options;

namespace ClubLibertador.Api.Infrastructure.Http;

public sealed class AppOptions
{
    /// <summary><c>APP_PUBLIC_URL</c>: the web app's public URL (local <c>http://localhost:5173</c>); its origin is the only trusted <c>Origin</c>.</summary>
    public string? PublicUrl { get; set; }

    /// <summary>The scheme, host and port of <see cref="PublicUrl"/> (<c>https://clublibertador.com</c>), or <c>null</c> when unset.</summary>
    public string? Origin =>
        Uri.TryCreate(PublicUrl, UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Authority) : null;

    internal static bool IsValid(AppOptions options) =>
        string.IsNullOrEmpty(options.PublicUrl)
        || (Uri.TryCreate(options.PublicUrl, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp));
}

/// <summary>
/// CSRF protection for cookie-authenticated routes: unsafe methods need an <c>Origin</c> header equal to <see cref="AppOptions.Origin"/>
/// (403 <c>origin_not_allowed</c> otherwise, also when no public URL is configured).
/// </summary>
internal sealed class SameOriginFilter(IOptions<AppOptions> options) : IEndpointFilter
{
    public ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        var request = context.HttpContext.Request;
        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method))
        {
            return next(context);
        }

        var expected = options.Value.Origin;
        var origin = request.Headers.Origin.ToString();
        if (expected is null || !string.Equals(origin, expected, StringComparison.OrdinalIgnoreCase))
        {
            return ValueTask.FromResult<object?>(TypedResults.Json(
                ApiErrors.Single(ErrorCodes.OriginNotAllowed, "The request must come from the club's web app."),
                statusCode: StatusCodes.Status403Forbidden));
        }

        return next(context);
    }
}

public static class SameOriginEndpointExtensions
{
    public static TBuilder RequireSameOrigin<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter<TBuilder, SameOriginFilter>();
}
