namespace ClubLibertador.Api.Common;

/// <summary>A domain failure that maps to a client-safe status, code and description.</summary>
public abstract class ApiException : Exception
{
    protected ApiException(int statusCode, string code, string description, Exception? innerException = null)
        : base(description, innerException)
    {
        StatusCode = statusCode;
        Code = code;
    }

    public int StatusCode { get; }

    public string Code { get; }

    /// <summary>Machine-readable context for the client (the error's <c>detail</c>), for example which limit was reached.</summary>
    public IReadOnlyDictionary<string, object>? Detail { get; init; }
}

/// <summary>A request that is well-formed but missing a required business input, with a specific code (not <c>invalid_field</c>).</summary>
public sealed class BadRequestException(string code, string description = "The request is invalid.")
    : ApiException(StatusCodes.Status400BadRequest, code, description);

/// <summary>Credentials or a session that don't identify a caller (endpoints that authenticate callers themselves).</summary>
public sealed class UnauthorizedException(string code, string description = "Authentication failed.")
    : ApiException(StatusCodes.Status401Unauthorized, code, description);

public sealed class NotFoundException(string code, string description = "The resource was not found.")
    : ApiException(StatusCodes.Status404NotFound, code, description);

public sealed class ConflictException(string code, string description = "The request conflicts with the current state.")
    : ApiException(StatusCodes.Status409Conflict, code, description);

public sealed class UnprocessableException(string code, string description = "The request can't be processed in the current state.")
    : ApiException(StatusCodes.Status422UnprocessableEntity, code, description);

/// <summary>A caller-specific lockout (not the route's rate limit) with its own code; answered with <c>Retry-After</c>.</summary>
public sealed class TooManyRequestsException(string code, TimeSpan retryAfter, string description = "Too many attempts. Try again later.")
    : ApiException(StatusCodes.Status429TooManyRequests, code, description)
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}

public sealed class DependencyUnavailableException(
    string code, string description = "A dependency is unavailable. Try again later.", Exception? innerException = null)
    : ApiException(StatusCodes.Status503ServiceUnavailable, code, description, innerException);
