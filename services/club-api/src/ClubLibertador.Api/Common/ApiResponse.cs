using System.Globalization;
using Microsoft.AspNetCore.Http.Extensions;

namespace ClubLibertador.Api.Common;

public sealed record ApiResponse<T>(T Content, ApiMetadata Metadata, IReadOnlyList<ApiLink> Links);

public sealed record ApiMetadata(int ContentItemCount, ApiPagination? Pagination = null);

public sealed record ApiPagination(int Offset, int Limit, long Total);

public sealed record ApiLink(string Rel, string Href);

public static class ApiResponse
{
    public static ApiResponse<T> Of<T>(T content) => new(content, new ApiMetadata(1), []);

    /// <summary>A small, bounded collection returned whole (no paging).</summary>
    public static ApiResponse<IReadOnlyList<T>> List<T>(IReadOnlyList<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return new(items, new ApiMetadata(items.Count), []);
    }

    public static ApiResponse<IReadOnlyList<T>> Page<T>(
        IReadOnlyList<T> items, int offset, int limit, long total, HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(request);

        var links = new List<ApiLink> { new("self", BuildHref(request, offset, limit)) };
        if (offset + limit < total)
        {
            links.Add(new ApiLink("next", BuildHref(request, offset + limit, limit)));
        }

        if (offset > 0)
        {
            links.Add(new ApiLink("prev", BuildHref(request, Math.Max(0, offset - limit), limit)));
        }

        var metadata = new ApiMetadata(items.Count, new ApiPagination(offset, limit, total));
        return new ApiResponse<IReadOnlyList<T>>(items, metadata, links);
    }

    private static string BuildHref(HttpRequest request, int offset, int limit)
    {
        var query = new QueryBuilder
        {
            { "offset", offset.ToString(CultureInfo.InvariantCulture) },
            { "limit", limit.ToString(CultureInfo.InvariantCulture) },
        };

        foreach (var (key, values) in request.Query)
        {
            if (key is "offset" or "limit")
            {
                continue;
            }

            foreach (var value in values)
            {
                query.Add(key, value ?? string.Empty);
            }
        }

        return $"{request.PathBase}{request.Path}{query.ToQueryString()}";
    }
}
