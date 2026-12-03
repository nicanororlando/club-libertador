namespace ClubLibertador.Api.Modules.Members.Public;

/// <summary>Who to tell about something (spec 20): the members module's audience queries for other modules.</summary>
public interface IMemberAudience
{
    const int MaxBatch = 500;

    /// <summary>
    /// The ids of members to notify of a new promotion in <paramref name="categoryId"/>: entitled now (the entitlement rule as a query), with
    /// the category among their favorites, new-promotion notifications on, and no deletion requested; ordered by id, after
    /// <paramref name="afterMemberId"/>, at most <paramref name="batchSize"/> (≤ <see cref="MaxBatch"/>).
    /// </summary>
    Task<IReadOnlyList<string>> FindNotifiableAsync(
        string categoryId, string? afterMemberId, int batchSize, CancellationToken cancellationToken);
}
