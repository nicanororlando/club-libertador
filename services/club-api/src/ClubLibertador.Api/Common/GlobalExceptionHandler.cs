using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using MongoDB.Driver;

namespace ClubLibertador.Api.Common;

/// <summary>Maps every exception to the error envelope; unexpected ones become a generic 500.</summary>
public sealed partial class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    private const string GenericError = "An unexpected error occurred.";

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            return true;
        }

        var (statusCode, body) = Map(exception);
        if (statusCode == StatusCodes.Status500InternalServerError)
        {
            LogUnexpected(logger, exception);
        }
        else if (statusCode == StatusCodes.Status503ServiceUnavailable)
        {
            LogDependencyUnavailable(logger, exception);
        }

        if (exception is TooManyRequestsException tooMany)
        {
            httpContext.Response.Headers.RetryAfter =
                Math.Max(1, (int)Math.Ceiling(tooMany.RetryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        await ApiErrors.WriteAsync(httpContext, statusCode, body);
        return true;
    }

    internal static (int StatusCode, ApiErrorResponse Body) Map(Exception exception) => exception switch
    {
        ValidationException validation => (StatusCodes.Status400BadRequest, FromValidation(validation)),
        ApiException api => (api.StatusCode, new ApiErrorResponse([new ApiError(api.Code, api.Message, Detail: api.Detail)])),
        BadHttpRequestException badRequest => FromBadRequest(badRequest),
        MongoException transient when transient.HasErrorLabel("TransientTransactionError") => (
            StatusCodes.Status503ServiceUnavailable,
            ApiErrors.Single(ErrorCodes.DependencyUnavailable, "A dependency is unavailable. Try again later.")),
        TimeoutException or MongoConnectionException => (
            StatusCodes.Status503ServiceUnavailable,
            ApiErrors.Single(ErrorCodes.DependencyUnavailable, "A dependency is unavailable. Try again later.")),
        _ => (StatusCodes.Status500InternalServerError, ApiErrors.Single(ErrorCodes.InternalError, GenericError)),
    };

    private static ApiErrorResponse FromValidation(ValidationException validation)
    {
        var errors = validation.Errors
            .Select(failure => new ApiError(ErrorCodes.InvalidField, failure.ErrorMessage, ToCamelCasePath(failure.PropertyName)))
            .ToList();

        return errors.Count > 0
            ? new ApiErrorResponse(errors)
            : ApiErrors.Single(ErrorCodes.InvalidRequest, "The request is invalid.");
    }

    private static (int, ApiErrorResponse) FromBadRequest(BadHttpRequestException exception) => exception.StatusCode switch
    {
        StatusCodes.Status413PayloadTooLarge => (
            StatusCodes.Status413PayloadTooLarge,
            ApiErrors.Single(ErrorCodes.PayloadTooLarge, "The request body is too large.")),
        StatusCodes.Status415UnsupportedMediaType => (
            StatusCodes.Status415UnsupportedMediaType,
            ApiErrors.Single(ErrorCodes.UnsupportedMediaType, "Only application/json request bodies are supported.")),
        _ => (StatusCodes.Status400BadRequest, ApiErrors.Single(ErrorCodes.InvalidRequest, "The request is malformed.")),
    };

    internal static string? ToCamelCasePath(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        var segments = path.Split('.');
        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            if (segment.Length > 0)
            {
                segments[i] = char.ToLowerInvariant(segment[0]) + segment[1..];
            }
        }

        return string.Join('.', segments);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception while processing the request")]
    private static partial void LogUnexpected(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A dependency is unavailable")]
    private static partial void LogDependencyUnavailable(ILogger logger, Exception exception);
}
