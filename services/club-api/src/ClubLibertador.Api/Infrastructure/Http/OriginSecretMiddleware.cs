using System.Security.Cryptography;
using System.Text;
using ClubLibertador.Api.Common;
using Microsoft.Extensions.Options;

namespace ClubLibertador.Api.Infrastructure.Http;

public sealed class OriginOptions
{
    /// <summary>
    /// <c>ORIGIN_SHARED_SECRET</c>: the edge adds it as <c>X-Origin-Secret</c>; required outside Development (startup fails without it),
    /// unset locally.
    /// </summary>
    public string? SharedSecret { get; set; }

    /// <summary><c>ORIGIN_SHARED_SECRET_PREVIOUS</c>: still accepted while the secret rotates.</summary>
    public string? SharedSecretPrevious { get; set; }
}

/// <summary>Rejects requests that didn't come through the edge (403 <c>origin_forbidden</c>), except platform probes.</summary>
internal sealed class OriginSecretMiddleware(RequestDelegate next, IOptions<OriginOptions> options)
{
    public const string HeaderName = "X-Origin-Secret";
    internal static readonly object VerifiedItemKey = new();

    private static readonly PathString[] ExemptPaths = ["/api/health/live", "/api/health/ready"];

    private readonly byte[]? _current = Hash(options.Value.SharedSecret);
    private readonly byte[]? _previous = Hash(options.Value.SharedSecretPrevious);

    public async Task InvokeAsync(HttpContext context)
    {
        if (_current is null || IsExempt(context.Request.Path))
        {
            await next(context);
            return;
        }

        if (!Matches(context.Request.Headers[HeaderName].ToString()))
        {
            await ApiErrors.WriteAsync(
                context,
                StatusCodes.Status403Forbidden,
                ApiErrors.Single(ErrorCodes.OriginForbidden, "The request must come through the public entry point."));
            return;
        }

        context.Items[VerifiedItemKey] = true;
        await next(context);
    }

    internal static bool IsVerified(HttpContext context) => context.Items.ContainsKey(VerifiedItemKey);

    private static bool IsExempt(PathString path) =>
        Array.Exists(ExemptPaths, exempt => path.Equals(exempt, StringComparison.OrdinalIgnoreCase));

    private bool Matches(string provided)
    {
        if (provided.Length == 0)
        {
            return false;
        }

        var hash = Hash(provided)!;
        var matchesCurrent = CryptographicOperations.FixedTimeEquals(hash, _current);
        var matchesPrevious = _previous is not null && CryptographicOperations.FixedTimeEquals(hash, _previous);
        return matchesCurrent | matchesPrevious;
    }

    // Hashing gives equal-length inputs, so the comparison time doesn't reveal the secret's length.
    private static byte[]? Hash(string? value) =>
        string.IsNullOrEmpty(value) ? null : SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
