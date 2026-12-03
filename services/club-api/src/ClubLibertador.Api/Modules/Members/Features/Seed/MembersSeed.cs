using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Features.Roles;
using ClubLibertador.Api.Modules.Members.Public;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Members.Features.Seed;

/// <summary>The synthetic members: deterministic names, <c>@example.com</c> emails, and a mix of plans and statuses.</summary>
internal static class MembersSeedData
{
    public const int SyntheticCount = 30;
    public const string SubjectPrefix = "seed|";

    private static readonly string[] FirstNames =
        ["Ana", "Bruno", "Carla", "Diego", "Elena", "Facundo", "Gabriela", "Hernán", "Inés", "Joaquín", "Lucía", "Martín", "Natalia", "Óscar", "Paula"];

    private static readonly string[] LastNames =
        ["Acosta", "Benítez", "Castro", "Domínguez", "Fernández", "Giménez", "Herrera", "Ibáñez", "Juárez", "López", "Medina", "Núñez", "Ortiz", "Pérez", "Romero"];

    /// <summary>The same <see cref="SyntheticCount"/> members for the same <paramref name="random"/> seed and clock.</summary>
    public static List<MemberDocument> Synthetic(Random random, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(random);
        var members = new List<MemberDocument>(SyntheticCount);
        for (var n = 1; n <= SyntheticCount; n++)
        {
#pragma warning disable CA5394 // Deterministic synthetic data, not security.
            var name = $"{FirstNames[random.Next(FirstNames.Length)]} {LastNames[random.Next(LastNames.Length)]}";
            var idBytes = new byte[16];
            random.NextBytes(idBytes);
#pragma warning restore CA5394
            var email = $"{SearchKey.Normalize(name).Replace(' ', '.')}.{n:00}@example.com";
            var member = New(new Guid(idBytes).ToString(), $"{SubjectPrefix}{n}", email, name, now.AddDays(n - SyntheticCount - 1));
            ApplyState(member, n, now);
            member.BusinessPlanUntil = BusinessPlanRule.Compute(member);
            members.Add(member);
        }

        return members;
    }

    /// <summary>A demo account's member: verified; admin, CUSTOMER, BUSINESS or PREMIUM active, or without plan (DEC-010 brief §1).</summary>
    public static MemberDocument Demo(DemoAccount account, string authSubject, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(account);
        var member = New(Guid.CreateVersion7(now).ToString(), authSubject, account.Email, account.Name, now);
        if (DemoSubscription(account, now) is { } subscription)
        {
            member.TrialUsed = true;
            member.Subscription = subscription;
        }

        member.BusinessPlanUntil = BusinessPlanRule.Compute(member);
        return member;
    }

    /// <summary>The demo account's plan (DEC-010 brief §1): socio CUSTOMER, comercio BUSINESS, premium PREMIUM, or none.</summary>
    public static PlanCode? DemoPlan(DemoAccount account) => account?.Key switch
    {
        "socio" => PlanCode.Customer,
        "comercio" => PlanCode.Business,
        "premium" => PlanCode.Premium,
        _ => null,
    };

    /// <summary>An active subscription of the demo account's plan, paid for a month, or <c>null</c> for accounts without a plan.</summary>
    public static SubscriptionState? DemoSubscription(DemoAccount account, DateTimeOffset now) => DemoPlan(account) is { } plan
        ? new SubscriptionState { Status = SubscriptionStatus.Active, Plan = plan, PaidThrough = BusinessTime.AddMonths(now, 1).UtcDateTime }
        : null;

    private static MemberDocument New(string publicId, string authSubject, string email, string name, DateTimeOffset createdAt) => new()
    {
        PublicId = publicId,
        AuthSubject = authSubject,
        Email = email,
        EmailLower = SearchKey.Normalize(email),
        EmailExact = MemberDocument.ExactKey(email),
        EmailVerified = true,
        DisplayName = name,
        NameKey = SearchKey.Normalize(name),
        CreatedAt = createdAt.UtcDateTime,
        UpdatedAt = createdAt.UtcDateTime,
    };

    /// <summary>Cycles through no plan, each plan, past due, paused, cancelled with access left, and complimentary access.</summary>
    private static void ApplyState(MemberDocument member, int n, DateTimeOffset now)
    {
        var plans = new[] { PlanCode.Customer, PlanCode.Business, PlanCode.Premium };
        var plan = plans[n % plans.Length];
        switch (n % 6)
        {
            case 0:
                break;
            case 1 or 2:
                member.TrialUsed = true;
                member.Subscription = new SubscriptionState
                {
                    Status = SubscriptionStatus.Active,
                    Plan = plan,
                    PaidThrough = BusinessTime.AddMonths(now, 1).UtcDateTime,
                };
                break;
            case 3:
                member.TrialUsed = true;
                member.Subscription = new SubscriptionState
                {
                    Status = SubscriptionStatus.PastDue,
                    Plan = plan,
                    PaidThrough = now.AddDays(-3).UtcDateTime,
                };
                break;
            case 4:
                member.TrialUsed = true;
                member.Subscription = n % 4 == 0
                    ? new SubscriptionState { Status = SubscriptionStatus.Paused, Plan = plan, PausedUntil = now.AddDays(20).UtcDateTime }
                    : new SubscriptionState { Status = SubscriptionStatus.Cancelled, Plan = plan, AccessUntil = now.AddDays(10).UtcDateTime };
                break;
            default:
                member.Complimentary = new ComplimentaryAccess
                {
                    Plan = plan,
                    Until = BusinessTime.AddMonths(now, 3).UtcDateTime,
                    GrantedBy = AuditLog.SeedActor,
                };
                break;
        }
    }
}

/// <summary>
/// Seeds the members: the <see cref="MembersSeedData.SyntheticCount"/> synthetic ones (<c>seed|{n}</c>, they can't sign in) and, when the
/// local identity provider published their subjects, the demo accounts. Creates only missing members (with <see cref="MemberCreated"/>)
/// and publishes every member id. Demo accounts that already existed (for example signed in before the seed) get their plan's active
/// subscription when they have none, and the admin account its role.
/// </summary>
internal sealed partial class MembersSeedContributor(
    IMembersRepository members,
    IMongoUnitOfWork unitOfWork,
    IOutbox outbox,
    AdminRoleService roles,
    BusinessEntitlementSync businessEntitlement,
    ILogger<MembersSeedContributor> logger) : ISeedContributor
{
    public string Name => "members";

    public int Order => SeedOrder.Members;

    public int Version => 2;

    public async Task<int> SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var created = 0;
        foreach (var member in MembersSeedData.Synthetic(context.Random, context.Now))
        {
            var (id, isNew) = await EnsureAsync(member, cancellationToken);
            context.Publish($"member:{member.AuthSubject}", id);
            created += isNew ? 1 : 0;
        }

        foreach (var account in DemoAccounts.All)
        {
            if (context.GetId(DemoAccounts.IdentityKey(account)) is not { } subject)
            {
                continue;
            }

            var (id, isNew) = await EnsureAsync(MembersSeedData.Demo(account, subject, context.Now), cancellationToken);
            context.Publish(DemoAccounts.MemberKey(account), id);
            await EnsureDemoStateAsync(account, id, context.Now, cancellationToken);
            created += isNew ? 1 : 0;
        }

        LogSeeded(logger, created);
        return created;
    }

    private async Task EnsureDemoStateAsync(DemoAccount account, string memberId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var member = await members.FindByIdAsync(memberId, cancellationToken);
        if (member is null)
        {
            return;
        }

        if (account == DemoAccounts.Admin && !member.IsAdmin)
        {
            await roles.SetAsync(memberId, isAdmin: true, AuditLog.SeedActor, cancellationToken);
        }

        if (member.Subscription is null && MembersSeedData.DemoSubscription(account, now) is { } subscription)
        {
            await unitOfWork.RunAsync(
                async session =>
                {
                    await members.SetSubscriptionAsync(memberId, subscription, now.UtcDateTime, session, cancellationToken);
                    await businessEntitlement.SyncAsync(memberId, now.UtcDateTime, session, cancellationToken);
                },
                cancellationToken);
        }
    }

    /// <summary>The member's id and whether it was created now; an existing member (same subject) is left as it is.</summary>
    private async Task<(string Id, bool Created)> EnsureAsync(MemberDocument member, CancellationToken cancellationToken)
    {
        if (await members.FindForAccessAsync(member.AuthSubject, cancellationToken) is { } existing)
        {
            return (existing.PublicId, false);
        }

        try
        {
            await unitOfWork.RunAsync(
                async session =>
                {
                    await members.InsertAsync(member, session, cancellationToken);
                    await outbox.AddAsync(new MemberCreated(member.PublicId), session, cancellationToken);
                },
                cancellationToken);
            return (member.PublicId, true);
        }
        catch (Exception exception) when (exception is MongoWriteException { WriteError.Category: ServerErrorCategory.DuplicateKey }
            or DependencyUnavailableException { Code: MongoUnitOfWork.BusyCode })
        {
            var winner = await members.FindForAccessAsync(member.AuthSubject, cancellationToken)
                ?? throw new InvalidOperationException("The seeded member conflicted but none exists.", exception);
            return (winner.PublicId, false);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Members seeded; Created={Created}")]
    private static partial void LogSeeded(ILogger logger, int created);
}
