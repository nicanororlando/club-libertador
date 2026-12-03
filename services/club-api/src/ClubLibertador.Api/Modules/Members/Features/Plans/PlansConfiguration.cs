using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Modules.Members.Public;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Members.Features.Plans;

/// <summary>One plan in configuration (<c>Plans:{i}:…</c>, environment <c>Plans__{i}__PriceArs</c>); defaults are DEC-001's.</summary>
public sealed class PlanOptions
{
    public string Code { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Monthly price in whole pesos.</summary>
    public int PriceArs { get; set; }

    public int FreeMonths { get; set; }

    public IList<string> Features { get; } = [];

    public bool Highlighted { get; set; }

    public int SortOrder { get; set; }
}

public sealed class PlansOptions
{
    public const string SectionName = "Plans";

    public IList<PlanOptions> Items { get; } = [];
}

/// <summary>Exactly the three plan codes, prices above zero, 0–12 free months, a name and at least one feature each.</summary>
internal sealed class PlansOptionsValidator : IValidateOptions<PlansOptions>
{
    public const int MaxFreeMonths = 12;

    public ValidateOptionsResult Validate(string? name, PlansOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = new List<string>();
        var expected = Enum.GetValues<PlanCode>().Select(UpperSnakeNames.Of).Order(StringComparer.Ordinal).ToList();
        var configured = options.Items.Select(p => p.Code).Order(StringComparer.Ordinal);
        if (!configured.SequenceEqual(expected, StringComparer.Ordinal))
        {
            failures.Add($"Plans must configure exactly the codes {string.Join(", ", expected)}.");
        }

        foreach (var plan in options.Items)
        {
            if (plan.PriceArs <= 0)
            {
                failures.Add($"Plans {plan.Code}: PriceArs must be greater than 0.");
            }

            if (plan.FreeMonths is < 0 or > MaxFreeMonths)
            {
                failures.Add($"Plans {plan.Code}: FreeMonths must be between 0 and {MaxFreeMonths}.");
            }

            if (string.IsNullOrWhiteSpace(plan.DisplayName) || plan.Features.Count == 0 || plan.Features.Any(string.IsNullOrWhiteSpace))
            {
                failures.Add($"Plans {plan.Code}: DisplayName and every feature must be set.");
            }
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

internal static class PlansCollections
{
    public const string Plans = "plans";
}

internal sealed class PlanDocument : IReferenceDocument
{
    public ObjectId Id { get; set; }

    public string Code { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public int PriceArs { get; set; }

    public string Currency { get; set; } = "ARS";

    public int FreeMonths { get; set; }

    public List<string> Features { get; set; } = [];

    public bool Highlighted { get; set; }

    public int SortOrder { get; set; }

    public bool Active { get; set; }

    public DateTime UpdatedAt { get; set; }

    public static PlanDocument From(PlanOptions plan) => new()
    {
        Code = plan.Code,
        DisplayName = plan.DisplayName,
        PriceArs = plan.PriceArs,
        FreeMonths = plan.FreeMonths,
        Features = [.. plan.Features],
        Highlighted = plan.Highlighted,
        SortOrder = plan.SortOrder,
    };
}

internal sealed class PlansIndexes : IIndexDefinitions
{
    public Task EnsureAsync(IMongoDatabase database, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        var keys = Builders<BsonDocument>.IndexKeys;
        return database.GetCollection<BsonDocument>(PlansCollections.Plans).Indexes.CreateManyAsync(
            [
                new(keys.Ascending("code"), new CreateIndexOptions { Name = "code_unique", Unique = true }),
                new(keys.Ascending("active").Ascending("sortOrder"), new CreateIndexOptions { Name = "active_sortOrder" }),
            ],
            cancellationToken);
    }
}

/// <summary>Upserts the configured plans at startup (after indexes and migrations).</summary>
internal sealed class PlansSeeder(ReferenceDataSeeder<PlanDocument> seeder, IOptions<PlansOptions> options) : IStartupSeed
{
    public Task SeedAsync(CancellationToken cancellationToken) =>
        seeder.SeedAsync(PlansCollections.Plans, [.. options.Value.Items.Select(PlanDocument.From)], cancellationToken);
}
