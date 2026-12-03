using System.Text.Json;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Health;
using Microsoft.AspNetCore.Http;

namespace ClubLibertador.UnitTests.Common;

public sealed class ApiResponseTests
{
    [Fact]
    public void Of_WrapsOneItemWithoutLinks()
    {
        var response = ApiResponse.Of("value");

        Assert.Equal("value", response.Content);
        Assert.Equal(1, response.Metadata.ContentItemCount);
        Assert.Null(response.Metadata.Pagination);
        Assert.Empty(response.Links);
    }

    [Fact]
    public void Page_FirstPage_HasSelfAndNextOnly()
    {
        var response = ApiResponse.Page(["a", "b"], offset: 0, limit: 2, total: 5, Request("?sort=-name"));

        Assert.Equal(2, response.Metadata.ContentItemCount);
        Assert.Equal(new ApiPagination(0, 2, 5), response.Metadata.Pagination);
        Assert.Equal(
            [new ApiLink("self", "/api/v1/things?offset=0&limit=2&sort=-name"), new ApiLink("next", "/api/v1/things?offset=2&limit=2&sort=-name")],
            response.Links);
    }

    [Fact]
    public void Page_MiddlePage_HasSelfNextAndPrev()
    {
        var response = ApiResponse.Page(["c", "d"], offset: 2, limit: 2, total: 5, Request("?offset=2&limit=2"));

        Assert.Equal(["self", "next", "prev"], response.Links.Select(l => l.Rel));
        Assert.Equal("/api/v1/things?offset=0&limit=2", response.Links[2].Href);
    }

    [Fact]
    public void Page_LastPage_HasNoNext()
    {
        var response = ApiResponse.Page(["e"], offset: 4, limit: 2, total: 5, Request(string.Empty));

        Assert.Equal(["self", "prev"], response.Links.Select(l => l.Rel));
    }

    [Fact]
    public void Serialization_UsesCamelCaseUpperSnakeEnumsAndWritesNulls_ExceptTheHealthVersion()
    {
        var options = new JsonSerializerOptions();
        JsonDefaults.Apply(options);

        var error = JsonSerializer.Serialize(ApiErrors.Single("not_found", "Missing"), options);
        var health = JsonSerializer.Serialize(new HealthResponse(HealthState.Up), options);

        Assert.Equal("""{"errors":[{"code":"not_found","description":"Missing","field":null,"detail":null}]}""", error);
        Assert.Equal("""{"status":"UP"}""", health);
    }

    private static HttpRequest Request(string query)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/v1/things";
        context.Request.QueryString = new QueryString(query.Length == 0 ? null : query);
        return context.Request;
    }
}
