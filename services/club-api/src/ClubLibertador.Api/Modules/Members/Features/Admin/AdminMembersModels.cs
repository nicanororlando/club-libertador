using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using FluentValidation;
using Microsoft.AspNetCore.Mvc;

namespace ClubLibertador.Api.Modules.Members.Features.Admin;

/// <summary>A member in the admin list (admin endpoints may return the email: the operators' privacy exception).</summary>
public sealed record AdminMemberSummary(
    string Id,
    string Email,
    string DisplayName,
    PlanCode? Plan,
    bool Entitled,
    SubscriptionStatus? SubscriptionStatus,
    DateTimeOffset? ComplimentaryUntil,
    bool IsAdmin,
    DateTimeOffset CreatedAt);

public sealed record AdminComplimentary(PlanCode Plan, DateTimeOffset Until, string GrantedBy);

public sealed record AdminMemberDetail(
    string Id,
    string Email,
    string DisplayName,
    PlanCode? Plan,
    bool Entitled,
    SubscriptionStatus? SubscriptionStatus,
    DateTimeOffset? ComplimentaryUntil,
    bool IsAdmin,
    DateTimeOffset CreatedAt,
    MeSubscription? Subscription,
    AdminComplimentary? Complimentary,
    bool TrialUsed,
    bool EmailVerified);

public sealed record MemberStatsResponse(long TotalMembers, long EntitledMembers, long PayingMembers, long ComplimentaryMembers);

/// <summary>Search and filter of <c>GET /admin/members</c>; paging and sort come from <c>PageRequest</c>.</summary>
public sealed record AdminMemberSearch([FromQuery(Name = "q")] string? Q, [FromQuery(Name = "status")] string? Status);

/// <summary>Complimentary access to grant: 1–24 calendar months of a plan.</summary>
public sealed record ComplimentaryRequest(int? Months, string? Plan);

internal static class AdminMemberStatus
{
    public const string None = "NONE";
    public const string Complimentary = "COMPLIMENTARY";

    public static IReadOnlyList<string> All { get; } =
        [None, .. Enum.GetValues<SubscriptionStatus>().Select(UpperSnakeNames.Of), Complimentary];
}

internal sealed class AdminMemberSearchValidator : AbstractValidator<AdminMemberSearch>
{
    public const int MaxQueryLength = 100;

    public AdminMemberSearchValidator()
    {
        RuleFor(s => s.Q).MaximumLength(MaxQueryLength);
        RuleFor(s => s.Status)
            .Must(status => status is null || AdminMemberStatus.All.Contains(status, StringComparer.Ordinal))
            .WithMessage($"status must be one of: {string.Join(", ", AdminMemberStatus.All)}");
    }
}

internal sealed class ComplimentaryRequestValidator : AbstractValidator<ComplimentaryRequest>
{
    public const int MaxMonths = 24;

    public ComplimentaryRequestValidator()
    {
        RuleFor(r => r.Months).NotNull().InclusiveBetween(1, MaxMonths);
        RuleFor(r => r.Plan)
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(plan => UpperSnakeNames.TryParse<PlanCode>(plan, out _))
            .WithMessage("plan must be one of: CUSTOMER, BUSINESS, PREMIUM");
    }
}
