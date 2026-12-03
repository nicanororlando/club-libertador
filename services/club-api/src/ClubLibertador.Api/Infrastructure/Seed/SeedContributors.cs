using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MongoDB.Driver;

namespace ClubLibertador.Api.Infrastructure.Seed;

/// <summary>
/// One module's share of the synthetic data for local and n2a (<c>POST /api/v1/admin/seed</c>). Contributors run in <see cref="Order"/>,
/// each once per <see cref="Version"/> (recorded in <c>seedRuns</c>; bump the version to seed again after changing the data), and create
/// only what is missing. Synthetic names and <c>@example.com</c> emails only, deterministic (<see cref="SeedContext.Random"/>).
/// <para>
/// Extension point: catalog businesses and promotions (specs 13, 14) and redemption records (spec 18) add their own contributors after
/// <see cref="SeedOrder.Categories"/>, reading earlier contributors' ids from <see cref="SeedContext"/> (for example the member of
/// <see cref="DemoAccounts.Comercio"/>, which gets a business and its promotion).
/// </para>
/// </summary>
public interface ISeedContributor
{
    /// <summary>Stable name, the key of its <c>seedRuns</c> marker.</summary>
    string Name { get; }

    int Order { get; }

    int Version { get; }

    /// <summary>The seed profile it belongs to (<see cref="SeedProfiles"/>); a run executes one profile's contributors.</summary>
    string Profile => SeedProfiles.Demo;

    /// <summary>Creates the missing data and publishes the ids later contributors need; returns how many documents it created.</summary>
    Task<int> SeedAsync(SeedContext context, CancellationToken cancellationToken);
}

/// <summary>
/// What a seed run creates: <see cref="Demo"/> (default; demo accounts and a small town), <see cref="Capacity"/> (spec 23: production-like
/// volume for the k6 suite, <c>POST /api/v1/admin/seed?profile=capacity</c>) or <see cref="Retention"/> (spec 22: a few records already
/// past each retention period, to verify the nightly jobs with <c>POST /api/v1/admin/retention/run</c>).
/// </summary>
public static class SeedProfiles
{
    public const string Demo = "demo";
    public const string Capacity = "capacity";
    public const string Retention = "retention";

    public static IReadOnlyList<string> All { get; } = [Demo, Capacity, Retention];

    /// <summary>How many back-dated records each retention contributor creates per data set.</summary>
    public const int RetentionRecords = 3;
}

/// <summary>
/// The capacity profile's volumes (spec 23), <c>Seed:Capacity:*</c>: 10,000 members (the first <see cref="Businesses"/> with a BUSINESS
/// plan), 150 businesses, 140 active promotions and 50,000 redemptions over 12 months. Ids and names are derived from the index
/// (<see cref="SeedIds"/>), so each module's contributor finds the others' records without passing thousands of ids.
/// </summary>
public sealed class CapacityOptions
{
    public const string SectionName = "Seed:Capacity";

    public int Members { get; set; } = 10_000;

    public int Businesses { get; set; } = 150;

    public int Promotions { get; set; } = 140;

    public int Redemptions { get; set; } = 50_000;

    public int Months { get; set; } = 12;

    public static string MemberId(int index) => SeedIds.For("capacity-member", index);

    public static string BusinessId(int index) => SeedIds.For("capacity-business", index);

    public static string PromotionId(int index) => SeedIds.For("capacity-promotion", index);

    public static string BusinessName(int index) => string.Create(CultureInfo.InvariantCulture, $"Comercio de prueba {index + 1:000}");

    public static string PromotionTitle(int index) => string.Create(CultureInfo.InvariantCulture, $"{(index % 4 + 1) * 10}% de descuento");

    internal static bool IsValid(CapacityOptions options) =>
        options.Members > 0 && options.Businesses is > 0 && options.Businesses <= options.Members
        && options.Promotions >= 0 && options.Promotions <= options.Businesses && options.Redemptions >= 0 && options.Months is >= 1 and <= 24
        && (options.Redemptions == 0 || options.Promotions > 0);
}

/// <summary>Deterministic public ids for synthetic data: the same kind and index give the same id on every database.</summary>
public static class SeedIds
{
    public static string For(string kind, int index) =>
        new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{kind}:{index}"))).AsSpan(0, 16)).ToString();
}

/// <summary>Bulk inserts that skip documents already there (unique ids), so a capacity run creates only what is missing.</summary>
public static class SeedBulk
{
    public const int BatchSize = 1000;
    private const int DuplicateKey = 11000;

    public static async Task<int> InsertMissingAsync<TDocument>(
        IMongoCollection<TDocument> collection, IEnumerable<TDocument> documents, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(documents);
        var inserted = 0;
        foreach (var batch in documents.Chunk(BatchSize))
        {
            try
            {
                await collection.InsertManyAsync(batch, new InsertManyOptions { IsOrdered = false }, cancellationToken);
                inserted += batch.Length;
            }
            catch (MongoBulkWriteException<TDocument> exception) when (exception.WriteErrors.All(e => e.Code == DuplicateKey))
            {
                inserted += batch.Length - exception.WriteErrors.Count;
            }
        }

        return inserted;
    }
}

public static class SeedOrder
{
    public const int DevIdentities = 0;
    public const int Members = 100;
    public const int Billing = 150;
    public const int Categories = 200;
    public const int Businesses = 300;
    public const int Promotions = 400;
    public const int Redemptions = 500;
}

/// <summary>
/// What a contributor gets: a fixed-seed <see cref="Random"/> (the same data on every database), the clock, and the ids published by the
/// contributors before it, also in earlier runs (they are stored with each contributor's marker).
/// </summary>
public sealed class SeedContext
{
    public const int FixedSeed = 20261201;

    private readonly IDictionary<string, string> _ids;
    private readonly Dictionary<string, string> _published = new(StringComparer.Ordinal);

    internal SeedContext(DateTimeOffset now, IDictionary<string, string> ids)
    {
        Now = now;
        _ids = ids;
    }

    public Random Random { get; } = new(FixedSeed);

    public DateTimeOffset Now { get; }

    internal IReadOnlyDictionary<string, string> Published => _published;

    public string? GetId(string key) => _ids.TryGetValue(key, out var id) ? id : null;

    public void Publish(string key, string id)
    {
        _ids[key] = id;
        _published[key] = id;
    }
}

/// <summary>An account every local and demo environment has; with <c>DevAuth</c> it signs in with <c>DevAuth:DemoPassword</c>.</summary>
public sealed record DemoAccount(string Key, string Email, string Name);

/// <summary>The local demo accounts (DEC-010 brief §1); <c>.local</c> addresses never receive mail.</summary>
public static class DemoAccounts
{
    /// <summary>Admin (also <c>Members:BootstrapAdminEmail</c> in Development).</summary>
    public static DemoAccount Admin { get; } = new("admin", "admin@club.local", "Administración Demo");

    /// <summary>CUSTOMER, active.</summary>
    public static DemoAccount Socio { get; } = new("socio", "socio@club.local", "Socio Demo");

    /// <summary>BUSINESS, active, with a business (spec 13); its promotion comes with spec 14's contributor.</summary>
    public static DemoAccount Comercio { get; } = new("comercio", "comercio@club.local", "Comercio Demo");

    /// <summary>PREMIUM, active, with a business (spec 13).</summary>
    public static DemoAccount Premium { get; } = new("premium", "premium@club.local", "Premium Demo");

    /// <summary>No subscription.</summary>
    public static DemoAccount Nuevo { get; } = new("nuevo", "nuevo@club.local", "Socio Nuevo");

    public static IReadOnlyList<DemoAccount> All { get; } = [Admin, Socio, Comercio, Premium, Nuevo];

    /// <summary>Key of the account's identity subject, published by the identity contributor.</summary>
    public static string IdentityKey(DemoAccount account) => $"identity:{account?.Key}";

    /// <summary>Key of the account's member id, published by the members contributor.</summary>
    public static string MemberKey(DemoAccount account) => $"member:{account?.Key}";
}
