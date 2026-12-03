using System.Globalization;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using Microsoft.OpenApi;

namespace ClubLibertador.Api.Infrastructure.Http;

public static class OpenApiRegistration
{
    public const string EnabledKey = "OpenApi:Enabled";

    public static IServiceCollection AddClubOpenApi(this IServiceCollection services)
    {
        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer((document, _, _) =>
            {
                document.Info.Title = "club-api";
                document.Info.Version = "v1";
                document.Servers?.Clear();
                return Task.CompletedTask;
            });
            options.AddOperationTransformer(async (operation, context, cancellationToken) =>
            {
                var metadata = context.Description.ActionDescriptor.EndpointMetadata;
                if (metadata.OfType<PagingOptions>().FirstOrDefault() is { } paging)
                {
                    AddPagingParameters(operation, paging);
                }

                if (metadata.OfType<OptionalJsonBodyMetadata>().FirstOrDefault() is { } body)
                {
                    operation.RequestBody = new OpenApiRequestBody
                    {
                        Required = false,
                        Content = new Dictionary<string, OpenApiMediaType>
                        {
                            ["application/json"] = new() { Schema = await context.GetOrCreateSchemaAsync(body.BodyType, null, cancellationToken) },
                        },
                    };
                }
            });
        });
        return services;
    }

    /// <summary>Documents <c>offset</c>, <c>limit</c> and <c>sort</c>, which <see cref="PageRequest"/> binds itself.</summary>
    internal static void AddPagingParameters(OpenApiOperation operation, PagingOptions paging)
    {
        operation.Parameters ??= [];
        operation.Parameters.Add(Query("offset", JsonSchemaType.Integer, "Zero-based offset; default 0."));
        operation.Parameters.Add(Query(
            "limit",
            JsonSchemaType.Integer,
            string.Create(CultureInfo.InvariantCulture, $"Page size, 1–{paging.MaxLimit}; default {paging.DefaultLimit}.")));
        if (paging.SortFields is { Count: > 0 } fields)
        {
            operation.Parameters.Add(Query(
                "sort",
                JsonSchemaType.String,
                $"Comma-separated among {string.Join(", ", fields)}; '-' prefix for descending; default {paging.DefaultSort}."));
        }
    }

    private static OpenApiParameter Query(string name, JsonSchemaType type, string description) => new()
    {
        Name = name,
        In = ParameterLocation.Query,
        Required = false,
        Description = description,
        Schema = new OpenApiSchema { Type = type },
    };

    /// <summary>Serves <c>/openapi/v1.json</c> only when <c>OpenApi:Enabled</c> is true (Development).</summary>
    public static WebApplication MapClubOpenApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (app.Configuration.GetValue<bool>(EnabledKey))
        {
            app.MapOpenApi().AllowAnonymous().RequireRateLimit(RateLimitPolicies.Default);
        }

        return app;
    }
}
