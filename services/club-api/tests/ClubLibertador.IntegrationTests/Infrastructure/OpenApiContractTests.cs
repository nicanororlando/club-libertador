using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using ClubLibertador.IntegrationTests.Support;

namespace ClubLibertador.IntegrationTests.Infrastructure;

/// <summary>The committed <c>openapi/v1.json</c> matches the generated document; <c>UPDATE_CONTRACT=1</c> rewrites it.</summary>
public sealed class OpenApiContractTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    [Fact]
    public async Task OpenApiDocument_MatchesTheCommittedContract()
    {
        var ct = TestContext.Current.CancellationToken;
        var generated = JsonNode.Parse(await factory.CreateClient().GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), ct));
        var path = Path.Combine(ServiceRoot(), "openapi", "v1.json");

        if (Environment.GetEnvironmentVariable("UPDATE_CONTRACT") == "1")
        {
            await File.WriteAllTextAsync(path, generated!.ToJsonString(Indented) + "\n", ct);
            return;
        }

        Assert.True(File.Exists(path), "openapi/v1.json is missing; run UPDATE_CONTRACT=1 dotnet test.");
        var committed = JsonNode.Parse(await File.ReadAllTextAsync(path, ct));
        Assert.True(
            JsonNode.DeepEquals(committed, generated),
            "The API contract changed. Review the change, then run UPDATE_CONTRACT=1 dotnet test to update openapi/v1.json.");
    }

    internal static string ServiceRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "ClubLibertador.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("ClubLibertador.slnx not found above the test output.");
    }
}
