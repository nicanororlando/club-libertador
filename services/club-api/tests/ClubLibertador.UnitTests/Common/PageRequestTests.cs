using ClubLibertador.Api.Common;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.AspNetCore.WebUtilities;

namespace ClubLibertador.UnitTests.Common;

public sealed class PageRequestTests
{
    private static readonly PagingOptions Options = new(DefaultLimit: 20, MaxLimit: 50, SortFields: ["name", "createdAt"], DefaultSort: "-createdAt");

    [Fact]
    public void Parse_NoParameters_UsesTheRouteDefaults()
    {
        var page = PageRequest.Parse(Query(string.Empty), Options);

        Assert.Equal(0, page.Offset);
        Assert.Equal(20, page.Limit);
        Assert.Equal([new SortField("createdAt", Descending: true)], page.Sort);
    }

    [Fact]
    public void Parse_ValidParameters_ReturnsThem()
    {
        var page = PageRequest.Parse(Query("?offset=40&limit=50&sort=name,-createdAt"), Options);

        Assert.Equal(40, page.Offset);
        Assert.Equal(50, page.Limit);
        Assert.Equal([new SortField("name", false), new SortField("createdAt", true)], page.Sort);
    }

    [Theory]
    [InlineData("?offset=-1", "offset")]
    [InlineData("?offset=abc", "offset")]
    [InlineData("?limit=0", "limit")]
    [InlineData("?limit=51", "limit")]
    [InlineData("?limit=1.5", "limit")]
    [InlineData("?sort=password", "sort")]
    [InlineData("?sort=name,", "sort")]
    public void Parse_InvalidParameter_ThrowsValidationForThatField(string query, string field)
    {
        var exception = Assert.Throws<ValidationException>(() => PageRequest.Parse(Query(query), Options));

        Assert.Equal(field, Assert.Single(exception.Errors).PropertyName);
    }

    [Fact]
    public void Parse_SortOnRouteWithoutSortFields_Throws()
    {
        var exception = Assert.Throws<ValidationException>(() => PageRequest.Parse(Query("?sort=name"), PagingOptions.Default));

        Assert.Equal("sort", Assert.Single(exception.Errors).PropertyName);
    }

    [Fact]
    public async Task BindAsync_ReadsTheEndpointPagingOptions()
    {
        var context = new DefaultHttpContext();
        context.Request.QueryString = new QueryString("?limit=50");
        context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(Options), "test"));

        var page = await PageRequest.BindAsync(context, null!);

        Assert.Equal(50, page!.Limit);
    }

    [Fact]
    public async Task BindAsync_WithoutEndpointOptions_AllowsAtMost100()
    {
        var context = new DefaultHttpContext();
        context.Request.QueryString = new QueryString("?limit=101");

        await Assert.ThrowsAsync<ValidationException>(async () => await PageRequest.BindAsync(context, null!));
    }

    [Fact]
    public void WithPaging_AddsTheOptionsAsMetadata()
    {
        var builder = new TestEndpointConventionBuilder();

        builder.WithPaging(Options);

        var endpoint = new RouteEndpointBuilder(_ => Task.CompletedTask, RoutePatternFactory.Parse("/x"), 0);
        builder.Apply(endpoint);
        Assert.Same(Options, endpoint.Metadata.OfType<PagingOptions>().Single());
    }

    private static QueryCollection Query(string query) =>
        new(QueryHelpers.ParseQuery(query));

    private sealed class TestEndpointConventionBuilder : IEndpointConventionBuilder
    {
        private readonly List<Action<EndpointBuilder>> _conventions = [];

        public void Add(Action<EndpointBuilder> convention) => _conventions.Add(convention);

        public void Apply(EndpointBuilder builder) => _conventions.ForEach(c => c(builder));
    }
}
