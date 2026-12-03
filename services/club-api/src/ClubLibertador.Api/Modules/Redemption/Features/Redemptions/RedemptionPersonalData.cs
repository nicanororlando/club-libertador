using ClubLibertador.Api.Common;
using ClubLibertador.Api.Modules.Redemption.Features.Credentials;
using ClubLibertador.Api.Modules.Redemption.Features.Devices;

namespace ClubLibertador.Api.Modules.Redemption.Features.Redemptions;

/// <summary>A redemption in the member's export: where, what and when.</summary>
public sealed record RedemptionExportItem(string BusinessName, string PromotionTitle, DateTimeOffset RedeemedAt, RedemptionMethod Method);

/// <summary>A counter device the member paired as a business owner.</summary>
public sealed record DeviceExportItem(string Name, DateTimeOffset PairedAt, DateTimeOffset LastSeenAt, DateTimeOffset? RevokedAt);

public sealed record RedemptionDataExport(IReadOnlyList<RedemptionExportItem> Redemptions, IReadOnlyList<DeviceExportItem> Devices);

/// <summary>
/// The redemption module's personal data (specs 10, 17, 18): exports the member's redemptions and, for an owner, the devices they paired;
/// erasing deletes their credentials, anonymizes their redemptions (member id and name → <c>deleted</c>; the business keeps its counts) and
/// revokes the devices they paired.
/// </summary>
internal sealed class RedemptionPersonalDataSource(
    ICredentialsRepository credentials,
    IRedemptionsRepository redemptions,
    ICounterDevicesRepository devices,
    TimeProvider timeProvider) : IPersonalDataSource
{
    public const int MaxExportedRedemptions = 5000;

    public string Name => "redemption";

    public async Task<object?> ExportAsync(string memberId, CancellationToken cancellationToken)
    {
        var own = await redemptions.ListByMemberAsync(memberId, MaxExportedRedemptions, cancellationToken);
        var paired = await devices.ListByOwnerAsync(memberId, DevicesService.MaxDevices * 10, cancellationToken);
        if (own.Count == 0 && paired.Count == 0)
        {
            return null;
        }

        return new RedemptionDataExport(
            [.. own.Select(r => new RedemptionExportItem(r.BusinessName, r.PromotionTitle, Utc(r.RedeemedAt), r.Method))],
            [.. paired.Select(d => new DeviceExportItem(d.Name, Utc(d.PairedAt), Utc(d.LastSeenAt), d.RevokedAt is { } at ? Utc(at) : null))]);
    }

    public async Task EraseAsync(string memberId, CancellationToken cancellationToken)
    {
        await credentials.DeleteByMemberAsync(memberId, cancellationToken);
        await redemptions.AnonymizeMemberAsync(memberId, cancellationToken);
        await devices.RevokeByOwnerAsync(memberId, DeviceRevokedReasons.OwnerDeleted, StoredTime.UtcNow(timeProvider), cancellationToken);
    }

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
