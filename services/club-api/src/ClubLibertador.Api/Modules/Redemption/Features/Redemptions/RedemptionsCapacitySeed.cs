using ClubLibertador.Api.Infrastructure.Seed;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace ClubLibertador.Api.Modules.Redemption.Features.Redemptions;

/// <summary>
/// The capacity profile's redemptions (spec 23): <see cref="CapacityOptions.Redemptions"/> records spread evenly over the last
/// <see cref="CapacityOptions.Months"/> months, round-robin over the capacity promotions and scattered over the capacity members, with the
/// same name snapshots the counter writes, so analytics and the admin report run on production-like volume. Inserted in bulk; only the
/// missing ones are created.
/// </summary>
internal sealed class RedemptionsCapacitySeedContributor(IMongoDatabase database, IOptions<CapacityOptions> options) : ISeedContributor
{
    private readonly IMongoCollection<RedemptionDocument> _redemptions =
        database.GetCollection<RedemptionDocument>(RedemptionCollections.Redemptions);

    public string Name => "capacity-redemptions";

    public string Profile => SeedProfiles.Capacity;

    public int Order => SeedOrder.Redemptions;

    public int Version => 1;

    public Task<int> SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var volumes = options.Value;
        var now = context.Now.UtcDateTime;
        var span = now - now.AddMonths(-volumes.Months);
        return SeedBulk.InsertMissingAsync(
            _redemptions,
            Enumerable.Range(0, volumes.Redemptions).Select(i => Redemption(i, volumes, RedeemedAt(now, span, i, volumes.Redemptions))),
            cancellationToken);
    }

    /// <summary>
    /// The <paramref name="index"/>-th of <paramref name="count"/> instants spread evenly over <paramref name="span"/> before
    /// <paramref name="now"/>; the product is taken in 128-bit ticks because <c>span * (index + 1)</c> overflows a TimeSpan.
    /// </summary>
    internal static DateTime RedeemedAt(DateTime now, TimeSpan span, int index, int count) =>
        now - TimeSpan.FromTicks((long)((Int128)span.Ticks * (index + 1) / (count + 1)));

    private static RedemptionDocument Redemption(int index, CapacityOptions volumes, DateTime redeemedAt)
    {
        var promotion = index % volumes.Promotions;
        var member = (int)(index * 7919L % volumes.Members);
        return new RedemptionDocument
        {
            PublicId = SeedIds.For("capacity-redemption", index),
            BusinessId = CapacityOptions.BusinessId(promotion),
            BusinessName = CapacityOptions.BusinessName(promotion),
            PromotionId = CapacityOptions.PromotionId(promotion),
            PromotionTitle = CapacityOptions.PromotionTitle(promotion),
            MemberId = CapacityOptions.MemberId(member),
            MemberDisplayName = $"Socio de prueba {member + 1}",
            DeviceId = SeedIds.For("capacity-device", promotion),
            Method = index % 5 == 0 ? RedemptionMethod.Words : RedemptionMethod.Qr,
            CredentialId = SeedIds.For("capacity-credential", index),
            RedeemedAt = redeemedAt,
        };
    }
}
