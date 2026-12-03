using System.ComponentModel.DataAnnotations;
using MongoDB.Driver;

namespace ClubLibertador.Api.Infrastructure.Mongo;

public sealed class MongoOptions
{
    /// <summary>A MongoDB URI that names the database (<c>MONGODB_URI</c>).</summary>
    [Required]
    public string ConnectionString { get; set; } = string.Empty;

    /// <summary>
    /// Connections per instance (<c>Mongo:MaxConnectionPoolSize</c>, 100): with up to 3 replicas this stays well under Atlas M0/Flex's
    /// 500-connection limit (spec 23).
    /// </summary>
    [Range(1, 500)]
    public int MaxConnectionPoolSize { get; set; } = 100;

    /// <summary>How long an operation waits for a usable server (<c>Mongo:ServerSelectionTimeout</c>, 5 s; the driver's 30 s default would hold requests during an outage).</summary>
    public TimeSpan ServerSelectionTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>TCP connect timeout (<c>Mongo:ConnectTimeout</c>, 5 s).</summary>
    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>How long a request waits for a pooled connection when all are busy (<c>Mongo:WaitQueueTimeout</c>, 10 s).</summary>
    public TimeSpan WaitQueueTimeout { get; set; } = TimeSpan.FromSeconds(10);

    internal static bool HasValidTimeouts(MongoOptions options) =>
        options.ServerSelectionTimeout > TimeSpan.Zero && options.ConnectTimeout > TimeSpan.Zero && options.WaitQueueTimeout > TimeSpan.Zero;

    internal void Apply(MongoClientSettings settings)
    {
        settings.MaxConnectionPoolSize = MaxConnectionPoolSize;
        settings.ServerSelectionTimeout = ServerSelectionTimeout;
        settings.ConnectTimeout = ConnectTimeout;
        settings.WaitQueueTimeout = WaitQueueTimeout;
    }

    internal string DatabaseName() => MongoUrl.Create(ConnectionString).DatabaseName;

    internal static bool NamesDatabase(MongoOptions options)
    {
        try
        {
            return !string.IsNullOrWhiteSpace(options.DatabaseName());
        }
        catch (MongoConfigurationException)
        {
            return false;
        }
    }
}
