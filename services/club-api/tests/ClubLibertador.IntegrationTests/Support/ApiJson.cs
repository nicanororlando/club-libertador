using System.Net.Http.Json;
using System.Text.Json;
using ClubLibertador.Api.Common;

namespace ClubLibertador.IntegrationTests.Support;

public static class ApiJson
{
    public static JsonSerializerOptions Options { get; } = Create();

    public static async Task<T> ContentAsync<T>(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<T>>(Options, TestContext.Current.CancellationToken);
        Assert.NotNull(body);
        return body.Content;
    }

    public static async Task<ApiResponse<T>> EnvelopeAsync<T>(HttpResponseMessage response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var body = await response.Content.ReadFromJsonAsync<ApiResponse<T>>(Options, TestContext.Current.CancellationToken);
        Assert.NotNull(body);
        return body;
    }

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        JsonDefaults.Apply(options);
        return options;
    }
}
