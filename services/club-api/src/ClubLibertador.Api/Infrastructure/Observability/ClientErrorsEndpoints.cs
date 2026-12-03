using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Http;
using ClubLibertador.Api.Infrastructure.RateLimiting;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ClubLibertador.Api.Infrastructure.Observability;

/// <summary>An error the web app caught and reports; logged as a warning with the correlation id.</summary>
public sealed record ClientErrorRequest(string? Message, string? Stack, string? Path, string? Release);

internal sealed class ClientErrorRequestValidator : AbstractValidator<ClientErrorRequest>
{
    public ClientErrorRequestValidator()
    {
        RuleFor(r => r.Message).NotEmpty().MaximumLength(500);
        RuleFor(r => r.Stack).MaximumLength(2000);
        RuleFor(r => r.Path).MaximumLength(200);
        RuleFor(r => r.Release).MaximumLength(40);
    }
}

public static partial class ClientErrorsEndpoints
{
    public const string Path = "/api/v1/client-errors";
    public const long MaxBodyBytes = 4 * 1024;
    public const string LogCategory = "ClientErrors";

    public static IServiceCollection AddClubClientErrors(this IServiceCollection services)
    {
        services.AddSingleton<IValidator<ClientErrorRequest>, ClientErrorRequestValidator>();
        return services;
    }

    public static IEndpointRouteBuilder MapClientErrorEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(Path, Report)
            .WithTags("Client errors")
            .WithName("reportClientError")
            .WithSummary("Records an error caught by the web app (anonymous, 10 per minute per IP, body up to 4 KB)")
            .AllowAnonymous()
            .RequireRateLimit(RateLimitPolicies.ClientErrors)
            .WithRequestBodyLimit(MaxBodyBytes)
            .Validate<ClientErrorRequest>()
            .Produces<ApiErrorResponse>(StatusCodes.Status400BadRequest)
            .Produces<ApiErrorResponse>(StatusCodes.Status413PayloadTooLarge)
            .Produces<ApiErrorResponse>(StatusCodes.Status429TooManyRequests)
            .Produces<ApiErrorResponse>(StatusCodes.Status503ServiceUnavailable);
        return app;
    }

    /// <summary>The path without its query string or fragment, which may carry tokens or personal data.</summary>
    internal static string? StripQueryAndFragment(string? path)
    {
        if (path is null)
        {
            return null;
        }

        var end = path.IndexOfAny(['?', '#']);
        return end < 0 ? path : path[..end];
    }

    private static Accepted Report(ClientErrorRequest request, HttpContext context, ILoggerFactory loggerFactory)
    {
        LogClientError(
            loggerFactory.CreateLogger(LogCategory),
            request.Message!,
            StripQueryAndFragment(request.Path),
            request.Release,
            request.Stack,
            CorrelationId.Get(context));
        return TypedResults.Accepted((string?)null);
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Client error {ClientMessage}; Path={ClientPath} Release={Release} CorrelationId={CorrelationId} Stack={ClientStack}")]
    private static partial void LogClientError(
        ILogger logger, string clientMessage, string? clientPath, string? release, string? clientStack, string? correlationId);
}
