using System.Diagnostics;
using System.Text.RegularExpressions;

namespace ClubLibertador.Api.Infrastructure.Http;

public static partial class CorrelationId
{
    public const string HeaderName = "X-Correlation-Id";
    private static readonly object ItemKey = new();

    /// <summary>The current request's correlation id, or <c>null</c> outside a request.</summary>
    public static string? Get(HttpContext? context) => context?.Items[ItemKey] as string;

    /// <summary>Reuses a well-formed incoming id (<c>[A-Za-z0-9-]{8,64}</c>), otherwise creates one.</summary>
    public static string Resolve(string? candidate) =>
        candidate is not null && Pattern().IsMatch(candidate) ? candidate : Guid.NewGuid().ToString();

    internal static void Set(HttpContext context, string id) => context.Items[ItemKey] = id;

    [GeneratedRegex(@"^[A-Za-z0-9-]{8,64}\z")]
    private static partial Regex Pattern();
}

/// <summary>Puts the correlation id in the request items, the log scope, the current span and the response.</summary>
internal sealed class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var id = CorrelationId.Resolve(context.Request.Headers[CorrelationId.HeaderName].ToString());
        CorrelationId.Set(context, id);
        Activity.Current?.SetTag("correlation.id", id);
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[CorrelationId.HeaderName] = id;
            return Task.CompletedTask;
        });

        using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id }))
        {
            await next(context);
        }
    }
}

/// <summary>Forwards the current request's correlation id on outbound calls.</summary>
internal sealed class CorrelationIdHandler(IHttpContextAccessor httpContextAccessor) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = CorrelationId.Get(httpContextAccessor.HttpContext);
        if (id is not null && !request.Headers.Contains(CorrelationId.HeaderName))
        {
            request.Headers.Add(CorrelationId.HeaderName, id);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
