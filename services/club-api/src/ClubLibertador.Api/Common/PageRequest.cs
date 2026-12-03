using System.Globalization;
using System.Reflection;
using FluentValidation;
using FluentValidation.Results;

namespace ClubLibertador.Api.Common;

public sealed record SortField(string Field, bool Descending);

/// <summary>Paging limits and the sort allowlist of one route, attached with <see cref="PagingEndpointExtensions.WithPaging{TBuilder}"/>.</summary>
public sealed record PagingOptions(
    int DefaultLimit = 20,
    int MaxLimit = 100,
    IReadOnlyCollection<string>? SortFields = null,
    string? DefaultSort = null)
{
    public static PagingOptions Default { get; } = new();
}

/// <summary><c>offset</c>, <c>limit</c> and <c>sort</c> from the query string, validated against the route's <see cref="PagingOptions"/>.</summary>
public sealed record PageRequest(int Offset, int Limit, IReadOnlyList<SortField> Sort)
{
    public static ValueTask<PageRequest?> BindAsync(HttpContext context, ParameterInfo parameter)
    {
        ArgumentNullException.ThrowIfNull(context);
        var options = context.GetEndpoint()?.Metadata.GetMetadata<PagingOptions>() ?? PagingOptions.Default;
        return ValueTask.FromResult<PageRequest?>(Parse(context.Request.Query, options));
    }

    public static PageRequest Parse(IQueryCollection query, PagingOptions options)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<ValidationFailure>();
        var offset = ParseInt(query, "offset", 0, 0, int.MaxValue, "offset must be a non-negative integer", failures);
        var limit = ParseInt(
            query, "limit", options.DefaultLimit, 1, options.MaxLimit,
            $"limit must be between 1 and {options.MaxLimit}", failures);
        var sort = ParseSort(query.TryGetValue("sort", out var raw) ? raw.ToString() : options.DefaultSort, options, failures);

        if (failures.Count > 0)
        {
            throw new ValidationException(failures);
        }

        return new PageRequest(offset, limit, sort);
    }

    private static int ParseInt(
        IQueryCollection query, string name, int fallback, int min, int max, string message, List<ValidationFailure> failures)
    {
        if (!query.TryGetValue(name, out var raw))
        {
            return fallback;
        }

        if (int.TryParse(raw.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value >= min && value <= max)
        {
            return value;
        }

        failures.Add(new ValidationFailure(name, message));
        return fallback;
    }

    private static List<SortField> ParseSort(string? raw, PagingOptions options, List<ValidationFailure> failures)
    {
        var fields = new List<SortField>();
        if (string.IsNullOrEmpty(raw))
        {
            return fields;
        }

        var allowed = options.SortFields ?? [];
        foreach (var part in raw.Split(','))
        {
            var descending = part.StartsWith('-');
            var name = descending ? part[1..] : part;
            if (!allowed.Contains(name, StringComparer.Ordinal))
            {
                var message = allowed.Count == 0
                    ? "sort is not supported on this route"
                    : $"sort fields must be among: {string.Join(", ", allowed)}";
                failures.Add(new ValidationFailure("sort", message));
                return [];
            }

            fields.Add(new SortField(name, descending));
        }

        return fields;
    }
}

public static class PagingEndpointExtensions
{
    public static TBuilder WithPaging<TBuilder>(this TBuilder builder, PagingOptions options)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(options);
}
