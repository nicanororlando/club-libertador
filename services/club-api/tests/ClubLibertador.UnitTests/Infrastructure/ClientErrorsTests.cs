using ClubLibertador.Api.Infrastructure.Observability;

namespace ClubLibertador.UnitTests.Infrastructure;

public sealed class ClientErrorsTests
{
    private readonly ClientErrorRequestValidator _validator = new();

    [Fact]
    public void Validate_WithinLimits_IsValid() =>
        Assert.True(_validator.Validate(new ClientErrorRequest(new string('m', 500), new string('s', 2000), new string('p', 200), new string('r', 40))).IsValid);

    [Fact]
    public void Validate_OnlyMessage_IsValid() =>
        Assert.True(_validator.Validate(new ClientErrorRequest("boom", null, null, null)).IsValid);

    [Theory]
    [InlineData(null, null, null, null, "Message")]
    [InlineData("", null, null, null, "Message")]
    [InlineData(501, null, null, null, "Message")]
    [InlineData("ok", 2001, null, null, "Stack")]
    [InlineData("ok", null, 201, null, "Path")]
    [InlineData("ok", null, null, 41, "Release")]
    public void Validate_OverTheLimitOrMissingMessage_IsInvalid(object? message, object? stack, object? path, object? release, string field)
    {
        var result = _validator.Validate(new ClientErrorRequest(Text(message), Text(stack), Text(path), Text(release)));

        var error = Assert.Single(result.Errors);
        Assert.Equal(field, error.PropertyName);
    }

    [Theory]
    [InlineData("/promociones/42?token=abc#frag", "/promociones/42")]
    [InlineData("/credencial#section", "/credencial")]
    [InlineData("/planes", "/planes")]
    [InlineData(null, null)]
    public void StripQueryAndFragment_RemovesEverythingAfterQuestionMarkOrHash(string? path, string? expected) =>
        Assert.Equal(expected, ClientErrorsEndpoints.StripQueryAndFragment(path));

    private static string? Text(object? value) => value switch
    {
        int length => new string('x', length),
        string text => text,
        _ => null,
    };
}
