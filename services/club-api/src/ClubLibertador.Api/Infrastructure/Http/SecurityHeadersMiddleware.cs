namespace ClubLibertador.Api.Infrastructure.Http;

/// <summary>The security headers baseline (<c>.github/playbooks/security.md</c>) on every response.</summary>
internal sealed class SecurityHeadersMiddleware(RequestDelegate next, IHostEnvironment environment)
{
    private readonly bool _includeHsts = !environment.IsDevelopment();

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            Apply(context.Response.Headers, _includeHsts);
            return Task.CompletedTask;
        });
        return next(context);
    }

    internal static void Apply(IHeaderDictionary headers, bool includeHsts)
    {
        headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
        headers.XFrameOptions = "DENY";
        if (string.IsNullOrEmpty(headers.CacheControl))
        {
            // Only endpoints serving public, caller-independent data set their own Cache-Control.
            headers.CacheControl = "no-store";
        }

        if (includeHsts)
        {
            headers.StrictTransportSecurity = "max-age=31536000; includeSubDomains";
        }

        headers.Remove("Server");
        headers.Remove("X-Powered-By");
    }
}
