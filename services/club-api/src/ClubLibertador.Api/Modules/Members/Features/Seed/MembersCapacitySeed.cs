using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Public;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Members.Features.Seed;

/// <summary>
/// The capacity profile's members (spec 23): <see cref="CapacityOptions.Members"/> synthetic members (<c>capacity-{n}@example.com</c>, no
/// identity, so nobody signs in as them), each with an active subscription: the first <see cref="CapacityOptions.Businesses"/> on BUSINESS
/// (they own the capacity businesses), the rest on CUSTOMER. Inserted in bulk without outbox events (no billing records, no
/// <c>MemberCreated</c>); only the missing ones are created.
/// </summary>
internal sealed class MembersCapacitySeedContributor(IMongoDatabase database, IOptions<CapacityOptions> options) : ISeedContributor
{
    private readonly IMongoCollection<MemberDocument> _members = database.GetCollection<MemberDocument>(MembersCollections.Members);

    public string Name => "capacity-members";

    public string Profile => SeedProfiles.Capacity;

    public int Order => SeedOrder.Members;

    public int Version => 1;

    public Task<int> SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var volumes = options.Value;
        var now = context.Now.UtcDateTime;
        return SeedBulk.InsertMissingAsync(_members, Enumerable.Range(0, volumes.Members).Select(i => Member(i, i < volumes.Businesses, now)), cancellationToken);
    }

    private static MemberDocument Member(int index, bool owner, DateTime now)
    {
        var email = $"capacity-{index + 1}@example.com";
        var name = $"Socio de prueba {index + 1}";
        return new MemberDocument
        {
            PublicId = CapacityOptions.MemberId(index),
            AuthSubject = $"capacity|{index + 1}",
            Email = email,
            EmailLower = SearchKey.Normalize(email),
            EmailExact = MemberDocument.ExactKey(email),
            EmailVerified = true,
            DisplayName = name,
            NameKey = SearchKey.Normalize(name),
            Subscription = new SubscriptionState { Status = SubscriptionStatus.Active, Plan = owner ? PlanCode.Business : PlanCode.Customer },
            TrialUsed = true,
            BusinessPlanUntil = owner ? DateTime.MaxValue : null,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }
}
