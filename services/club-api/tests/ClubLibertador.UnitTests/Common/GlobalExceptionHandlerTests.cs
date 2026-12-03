using System.Text.Json;
using ClubLibertador.Api.Common;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClubLibertador.UnitTests.Common;

public sealed class GlobalExceptionHandlerTests
{
    public static TheoryData<Exception, int, string> Mappings => new()
    {
        { new NotFoundException("plan_not_found"), 404, "plan_not_found" },
        { new ConflictException("version_conflict"), 409, "version_conflict" },
        { new UnprocessableException("subscription_inactive"), 422, "subscription_inactive" },
        { new DependencyUnavailableException("payments_unavailable"), 503, "payments_unavailable" },
        { new TimeoutException("server selection"), 503, ErrorCodes.DependencyUnavailable },
        { TransientTransactionError(), 503, ErrorCodes.DependencyUnavailable },
        { new BadHttpRequestException("too big", 413), 413, ErrorCodes.PayloadTooLarge },
        { new BadHttpRequestException("wrong type", 415), 415, ErrorCodes.UnsupportedMediaType },
        { new BadHttpRequestException("bad json"), 400, ErrorCodes.InvalidRequest },
        { new ValidationException("no details"), 400, ErrorCodes.InvalidRequest },
        { new InvalidOperationException("connection string mongodb://user:pass@host"), 500, ErrorCodes.InternalError },
    };

    [Theory]
    [MemberData(nameof(Mappings))]
    public void Map_ReturnsStatusAndCode(Exception exception, int status, string code)
    {
        var (statusCode, body) = GlobalExceptionHandler.Map(exception);

        Assert.Equal(status, statusCode);
        Assert.Equal(code, Assert.Single(body.Errors).Code);
    }

    [Fact]
    public void Map_ValidationFailures_ReturnsOneInvalidFieldPerFailureWithCamelCasePath()
    {
        var exception = new ValidationException(
        [
            new ValidationFailure("Limit", "limit must be between 1 and 100"),
            new ValidationFailure("Items[2].Quantity", "quantity must be positive"),
        ]);

        var (statusCode, body) = GlobalExceptionHandler.Map(exception);

        Assert.Equal(400, statusCode);
        Assert.Equal(
            [new ApiError(ErrorCodes.InvalidField, "limit must be between 1 and 100", "limit"), new ApiError(ErrorCodes.InvalidField, "quantity must be positive", "items[2].quantity")],
            body.Errors);
    }

    [Fact]
    public void Map_ApiExceptionWithDetail_KeepsTheDetail()
    {
        var detail = new Dictionary<string, object> { ["limit"] = "ONCE_PER_DAY" };

        var (statusCode, body) = GlobalExceptionHandler.Map(new UnprocessableException("redemption_limit_reached") { Detail = detail });

        Assert.Equal(422, statusCode);
        Assert.Equal(detail, Assert.Single(body.Errors).Detail);
    }

    [Fact]
    public async Task TryHandleAsync_TooManyRequests_Writes429WithRetryAfter()
    {
        var context = NewContext();

        await new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance)
            .TryHandleAsync(context, new TooManyRequestsException("device_locked", TimeSpan.FromSeconds(90.2)), TestContext.Current.CancellationToken);

        Assert.Equal(429, context.Response.StatusCode);
        Assert.Equal("91", context.Response.Headers.RetryAfter.ToString());
    }

    [Fact]
    public async Task TryHandleAsync_UnexpectedException_WritesGeneric500()
    {
        var context = NewContext();

        var handled = await new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance)
            .TryHandleAsync(context, new InvalidOperationException("internal detail"), TestContext.Current.CancellationToken);

        Assert.True(handled);
        Assert.Equal(500, context.Response.StatusCode);
        var body = ReadBody(context);
        Assert.Equal(ErrorCodes.InternalError, body.Errors[0].Code);
        Assert.DoesNotContain("internal detail", body.Errors[0].Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TryHandleAsync_DependencyUnavailable_Writes503()
    {
        var context = NewContext();

        await new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance)
            .TryHandleAsync(context, new DependencyUnavailableException("payments_unavailable"), TestContext.Current.CancellationToken);

        Assert.Equal(503, context.Response.StatusCode);
        Assert.Equal("payments_unavailable", ReadBody(context).Errors[0].Code);
    }

    [Fact]
    public async Task TryHandleAsync_ClientAborted_WritesNothing()
    {
        var context = NewContext();
        using var aborted = new CancellationTokenSource();
        await aborted.CancelAsync();
        context.RequestAborted = aborted.Token;

        var handled = await new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance)
            .TryHandleAsync(context, new OperationCanceledException(aborted.Token), TestContext.Current.CancellationToken);

        Assert.True(handled);
        Assert.Equal(0, context.Response.Body.Length);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("Name", "name")]
    [InlineData("Address.Street", "address.street")]
    public void ToCamelCasePath_LowersTheFirstLetterOfEachSegment(string? path, string? expected) =>
        Assert.Equal(expected, GlobalExceptionHandler.ToCamelCasePath(path));

    private static DefaultHttpContext NewContext() => new() { Response = { Body = new MemoryStream() } };

    private static ApiErrorResponse ReadBody(HttpContext context)
    {
        context.Response.Body.Position = 0;
        return JsonSerializer.Deserialize<ApiErrorResponse>(context.Response.Body, JsonSerializerOptions.Web)!;
    }

    private static MongoDB.Driver.MongoException TransientTransactionError()
    {
        var exception = new MongoDB.Driver.MongoException("write conflict");
        exception.AddErrorLabel("TransientTransactionError");
        return exception;
    }
}
