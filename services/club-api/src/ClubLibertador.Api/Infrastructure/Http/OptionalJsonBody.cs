using System.Text.Json;

namespace ClubLibertador.Api.Infrastructure.Http;

/// <summary>An optional JSON request body the handler reads itself, documented in OpenAPI by <see cref="OpenApiRegistration"/>.</summary>
public sealed record OptionalJsonBodyMetadata(Type BodyType);

/// <summary>
/// Optional JSON bodies on methods where minimal APIs don't infer one (<c>DELETE</c>). Declaring the body as a parameter would add
/// accepts metadata, and routing would then skip the endpoint for requests without a body instead of letting the handler answer 400.
/// </summary>
public static class OptionalJsonBody
{
    public static RouteHandlerBuilder WithOptionalJsonBody<TBody>(this RouteHandlerBuilder builder) =>
        builder.WithMetadata(new OptionalJsonBodyMetadata(typeof(TBody)));

    /// <summary>The body, or <c>null</c> when there is none or it isn't valid JSON for <typeparamref name="TBody"/>.</summary>
    public static async Task<TBody?> ReadAsync<TBody>(HttpRequest request, CancellationToken cancellationToken)
        where TBody : class
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.HasJsonContentType())
        {
            return null;
        }

        try
        {
            return await request.ReadFromJsonAsync<TBody>(cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
