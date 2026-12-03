namespace ClubLibertador.Api.Modules.Members.Public;

/// <summary>A member as other modules may show it.</summary>
public sealed record MemberSummary(string Id, string Email, string DisplayName, PlanCode? EffectivePlan, bool Entitled);

/// <summary>What billing needs to start a checkout (spec 09): the payer's email and whether the free trial was already used.</summary>
public sealed record MemberBillingProfile(string Id, string Email, string DisplayName, bool TrialUsed);

public interface IMemberDirectory
{
    const int MaxBatch = 100;

    Task<MemberSummary?> GetAsync(string memberId, CancellationToken cancellationToken);

    /// <summary>The members found among <paramref name="memberIds"/> (at most <see cref="MaxBatch"/>); unknown ids are skipped.</summary>
    Task<IReadOnlyList<MemberSummary>> GetManyAsync(IReadOnlyCollection<string> memberIds, CancellationToken cancellationToken);

    /// <summary>The member's billing profile, or <c>null</c> when there is no such member.</summary>
    Task<MemberBillingProfile?> GetBillingProfileAsync(string memberId, CancellationToken cancellationToken);
}
