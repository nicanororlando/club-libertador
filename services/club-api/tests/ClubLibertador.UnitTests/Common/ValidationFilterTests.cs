using ClubLibertador.Api.Common;
using FluentValidation;
using Microsoft.AspNetCore.Http;

namespace ClubLibertador.UnitTests.Common;

public sealed class ValidationFilterTests
{
    public sealed record CreateThing(string Name);

    private static readonly InlineValidator<CreateThing> Validator = CreateValidator();

    [Fact]
    public async Task InvokeAsync_ValidRequest_CallsNext()
    {
        var result = await new ValidationFilter<CreateThing>(Validator).InvokeAsync(Context(new CreateThing("ok")), _ => ValueTask.FromResult<object?>("next"));

        Assert.Equal("next", result);
    }

    [Fact]
    public async Task InvokeAsync_InvalidRequest_ThrowsWithEachFailure()
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(async () =>
            await new ValidationFilter<CreateThing>(Validator).InvokeAsync(Context(new CreateThing(string.Empty)), _ => ValueTask.FromResult<object?>(null)));

        Assert.Equal("Name", Assert.Single(exception.Errors).PropertyName);
    }

    [Fact]
    public async Task InvokeAsync_MissingBody_Throws()
    {
        await Assert.ThrowsAsync<ValidationException>(async () =>
            await new ValidationFilter<CreateThing>(Validator).InvokeAsync(Context(), _ => ValueTask.FromResult<object?>(null)));
    }

    private static DefaultEndpointFilterInvocationContext Context(params object[] arguments) =>
        new(new DefaultHttpContext(), arguments);

    private static InlineValidator<CreateThing> CreateValidator()
    {
        var validator = new InlineValidator<CreateThing>();
        validator.RuleFor(t => t.Name).NotEmpty().MaximumLength(10);
        return validator;
    }
}
