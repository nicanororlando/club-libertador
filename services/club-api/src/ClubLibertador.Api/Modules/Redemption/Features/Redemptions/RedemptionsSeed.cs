using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Modules.Catalog.Public;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.Api.Modules.Redemption.Features.Devices;

namespace ClubLibertador.Api.Modules.Redemption.Features.Redemptions;

/// <summary>
/// Seed (spec 18): for every seeded business that is visible and has a promotion, <see cref="DevicesPerBusiness"/> counter devices (their
/// cookies are never issued, so they only show in the owner's list; pair a real phone with the owner flow) and its share of
/// <see cref="TotalRedemptions"/> redemptions by seeded entitled members over the last <see cref="Days"/> days, a few of them in the last
/// hours so "today" has data. Skips businesses that already have devices or redemptions.
/// </summary>
internal sealed class RedemptionsSeedContributor(
    IBusinessDirectory directory,
    IMemberDirectory members,
    ICounterDevicesRepository devices,
    IRedemptionsRepository redemptions) : ISeedContributor
{
    public const int DevicesPerBusiness = 2;
    public const int TotalRedemptions = 200;
    public const int Days = 60;
    public const int RecentPerBusiness = 3;
    private const int MaxSyntheticMembers = 30;

    public string Name => "redemptions";

    public int Order => SeedOrder.Redemptions;

    public int Version => 1;

    public async Task<int> SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var businesses = await BusinessesAsync(context, cancellationToken);
        var redeemers = await RedeemersAsync(context, cancellationToken);
        if (businesses.Count == 0 || redeemers.Count == 0)
        {
            return 0;
        }

        var created = 0;
        var share = TotalRedemptions / businesses.Count;
        foreach (var (business, promotion) in businesses)
        {
            if (await devices.CountActiveAsync(business.BusinessId, cancellationToken) > 0
                || await redemptions.CountAsync(new RedemptionFilter(null, null, business.BusinessId), cancellationToken) > 0)
            {
                continue;
            }

            var paired = await PairAsync(business, context.Now.UtcDateTime.AddDays(-Days - 1), cancellationToken);
            var rows = Redemptions(context, business, promotion, paired, redeemers, share);
            await redemptions.InsertManyAsync(rows, cancellationToken);
            created += paired.Count + rows.Count;
        }

        return created;
    }

    private async Task<List<(BusinessSummary Business, VisiblePromotion Promotion)>> BusinessesAsync(
        SeedContext context, CancellationToken cancellationToken)
    {
        var owners = new[] { context.GetId(DemoAccounts.MemberKey(DemoAccounts.Comercio)), context.GetId(DemoAccounts.MemberKey(DemoAccounts.Premium)) }
            .Concat(Enumerable.Range(1, MaxSyntheticMembers).Select(n => context.GetId($"member:seed|{n}")))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal);
        var found = new List<(BusinessSummary, VisiblePromotion)>();
        foreach (var owner in owners)
        {
            if (await directory.GetByOwnerAsync(owner, cancellationToken) is { Visible: true } business
                && await directory.GetVisiblePromotionAsync(business.BusinessId, cancellationToken) is { } promotion)
            {
                found.Add((business, promotion));
            }
        }

        return found;
    }

    private async Task<List<MemberSummary>> RedeemersAsync(SeedContext context, CancellationToken cancellationToken)
    {
        var ids = new[] { context.GetId(DemoAccounts.MemberKey(DemoAccounts.Socio)), context.GetId(DemoAccounts.MemberKey(DemoAccounts.Premium)) }
            .Concat(Enumerable.Range(1, MaxSyntheticMembers).Select(n => context.GetId($"member:seed|{n}")))
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var summaries = await members.GetManyAsync(ids, cancellationToken);
        return [.. summaries.Where(m => m.Entitled).OrderBy(m => m.Id, StringComparer.Ordinal)];
    }

    private async Task<List<CounterDeviceDocument>> PairAsync(BusinessSummary business, DateTime pairedAt, CancellationToken cancellationToken)
    {
        var paired = new List<CounterDeviceDocument>(DevicesPerBusiness);
        for (var n = 1; n <= DevicesPerBusiness; n++)
        {
            var device = new CounterDeviceDocument
            {
                PublicId = Guid.CreateVersion7().ToString(),
                BusinessId = business.BusinessId,
                OwnerMemberId = business.OwnerMemberId,
                Name = $"Caja {n}",
                TokenHash = DeviceSecrets.Hash(DeviceSecrets.NewToken()),
                PairedAt = pairedAt,
                LastSeenAt = pairedAt,
            };
            await devices.InsertAsync(device, cancellationToken);
            paired.Add(device);
        }

        return paired;
    }

    private static List<RedemptionDocument> Redemptions(
        SeedContext context,
        BusinessSummary business,
        VisiblePromotion promotion,
        List<CounterDeviceDocument> paired,
        List<MemberSummary> redeemers,
        int count)
    {
        var now = context.Now.UtcDateTime;
        var rows = new List<RedemptionDocument>(count);
        for (var i = 0; i < count; i++)
        {
            var ago = i < RecentPerBusiness
                ? TimeSpan.FromMinutes(context.Random.Next(1, 180))
                : TimeSpan.FromMinutes(context.Random.Next(180, Days * 24 * 60));
            var member = redeemers[context.Random.Next(redeemers.Count)];
            var redeemedAt = StoredTime.Truncate(now - ago);
            rows.Add(new RedemptionDocument
            {
                PublicId = Guid.CreateVersion7(new DateTimeOffset(redeemedAt, TimeSpan.Zero)).ToString(),
                BusinessId = business.BusinessId,
                BusinessName = business.Name,
                PromotionId = promotion.PromotionId,
                PromotionTitle = promotion.Title,
                MemberId = member.Id,
                MemberDisplayName = member.DisplayName,
                DeviceId = paired[i % paired.Count].PublicId,
                Method = context.Random.Next(5) == 0 ? RedemptionMethod.Words : RedemptionMethod.Qr,
                CredentialId = $"seed-{Guid.NewGuid():N}",
                RedeemedAt = redeemedAt,
            });
        }

        return rows;
    }
}
