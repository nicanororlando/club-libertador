using MongoDB.Driver;
using Testcontainers.MongoDb;

namespace ClubLibertador.IntegrationTests.Support;

/// <summary>
/// The MongoDB server for the test run: <c>MONGO_TEST_URI</c> when set (a local replica set),
/// otherwise one Testcontainers <c>mongo:8</c> replica set shared by every test class.
/// Each test class uses its own <c>club-libertador-test-{guid}</c> database and drops it.
/// </summary>
public static class MongoServer
{
    public const string TestUriVariable = "MONGO_TEST_URI";
    public const string DatabasePrefix = "club-libertador-test-";

    private static readonly Lazy<Task<string>> BaseUri = new(StartAsync, LazyThreadSafetyMode.ExecutionAndPublication);

    public static string NewDatabaseName() => $"{DatabasePrefix}{Guid.NewGuid():N}";

    public static async Task<string> ConnectionStringForAsync(string databaseName)
    {
        EnsureTestDatabase(databaseName);
        var builder = new MongoUrlBuilder(await BaseUri.Value) { DatabaseName = databaseName };
        if (!string.IsNullOrEmpty(builder.Username) && string.IsNullOrEmpty(builder.AuthenticationSource))
        {
            builder.AuthenticationSource = "admin";
        }

        return builder.ToString();
    }

    public static async Task DropAsync(string databaseName)
    {
        EnsureTestDatabase(databaseName);
        using var client = new MongoClient(await ConnectionStringForAsync(databaseName));
        await client.DropDatabaseAsync(databaseName);
    }

    private static void EnsureTestDatabase(string databaseName)
    {
        if (!databaseName.StartsWith(DatabasePrefix, StringComparison.Ordinal))
        {
            throw new ArgumentException($"Tests only use {DatabasePrefix}* databases.", nameof(databaseName));
        }
    }

    private static async Task<string> StartAsync()
    {
        var configured = Environment.GetEnvironmentVariable(TestUriVariable);
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured;
        }

        var container = new MongoDbBuilder("mongo:8").WithReplicaSet().Build();
        await container.StartAsync();
        return container.GetConnectionString();
    }
}
