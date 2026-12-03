namespace ClubLibertador.Api.Infrastructure.Http;

/// <summary>The caller's IP for rate limiting.</summary>
internal static class ClientIp
{
    public const string EdgeHeader = "CF-Connecting-IP";

    /// <summary>
    /// The edge's <c>CF-Connecting-IP</c> only when the origin secret proved the request came through the edge
    /// (otherwise a client could pick its own partition), else the connection's address.
    /// </summary>
    public static string Resolve(HttpContext context)
    {
        if (OriginSecretMiddleware.IsVerified(context)
            && context.Request.Headers[EdgeHeader].ToString() is { Length: > 0 } edgeIp)
        {
            return edgeIp;
        }

        return context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }
}
