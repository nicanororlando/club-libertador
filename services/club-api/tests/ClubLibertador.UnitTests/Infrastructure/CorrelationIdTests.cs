using System.Net;
using ClubLibertador.Api.Infrastructure.Http;
using Microsoft.AspNetCore.Http;

namespace ClubLibertador.UnitTests.Infrastructure;

public sealed class CorrelationIdTests
{
    [Theory]
    [InlineData("abcd1234")]
    [InlineData("0f8fad5b-d9cb-469f-a165-70867728950e")]
    public void Resolve_WellFormedId_IsReused(string id) => Assert.Equal(id, CorrelationId.Resolve(id));

    [Theory]
    [InlineData(null)]
    [InlineData("short")]
    [InlineData("has space 123")]
    [InlineData("abcd1234\n")]
    [InlineData("a,b,c,d,e,f,g")]
    public void Resolve_MissingOrMalformed_CreatesNewGuid(string? id) =>
        Assert.True(Guid.TryParse(CorrelationId.Resolve(id), out _));

    [Fact]
    public void Resolve_LongerThan64_CreatesNewGuid() =>
        Assert.True(Guid.TryParse(CorrelationId.Resolve(new string('a', 65)), out _));

    [Fact]
    public async Task Handler_InsideRequest_ForwardsTheId()
    {
        var context = new DefaultHttpContext();
        CorrelationId.Set(context, "corr-12345");
        var inner = new CapturingHandler();
        using var client = new HttpClient(new CorrelationIdHandler(new HttpContextAccessor { HttpContext = context }) { InnerHandler = inner });

        await client.GetAsync(new Uri("https://example.invalid/"), TestContext.Current.CancellationToken);

        Assert.Equal("corr-12345", Assert.Single(inner.Request!.Headers.GetValues(CorrelationId.HeaderName)));
    }

    [Fact]
    public async Task Handler_OutsideRequest_AddsNothing()
    {
        var inner = new CapturingHandler();
        using var client = new HttpClient(new CorrelationIdHandler(new HttpContextAccessor()) { InnerHandler = inner });

        await client.GetAsync(new Uri("https://example.invalid/"), TestContext.Current.CancellationToken);

        Assert.False(inner.Request!.Headers.Contains(CorrelationId.HeaderName));
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
