using System.Diagnostics.Metrics;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Observability;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Modules.Catalog.Public;
using FluentValidation;

namespace ClubLibertador.Api.Modules.Redemption.Features.Devices;

/// <summary>A one-time code shown to the owner (<c>XXXX-XXXX</c>), valid until <see cref="ExpiresAt"/>.</summary>
public sealed record PairingCodeResponse(string Code, DateTimeOffset ExpiresAt);

/// <summary>A paired, unrevoked counter device as its owner sees it.</summary>
public sealed record DeviceResponse(string Id, string Name, DateTimeOffset PairedAt, DateTimeOffset LastSeenAt);

/// <summary>The phone's pairing: the owner's code and a name for the device (<c>"Caja 1"</c>).</summary>
public sealed record PairDeviceRequest(string? Code, string? Name);

public sealed record PairedDeviceResponse(string DeviceId, string BusinessName);

public sealed record DevicePromotion(string Title, DateTimeOffset ExpiresAt);

/// <summary>What the counter screen shows: the device, its business and the promotion it redeems (or <c>null</c>).</summary>
public sealed record CurrentDeviceResponse(string DeviceName, string BusinessName, DevicePromotion? Promotion);

internal static class DeviceErrorCodes
{
    public const string BusinessNotFound = "business_not_found";
    public const string BusinessSuspended = "business_suspended";
    public const string DeviceNotFound = "device_not_found";
    public const string InvalidPairingCode = "invalid_pairing_code";
    public const string DeviceLimitReached = "device_limit_reached";
}

internal sealed class PairDeviceRequestValidator : AbstractValidator<PairDeviceRequest>
{
    public PairDeviceRequestValidator()
    {
        RuleFor(r => r.Code).NotEmpty().MaximumLength(DeviceSecrets.MaxCodeInputLength);
        RuleFor(r => r.Name)
            .Must(name => name?.Trim().Length is >= CounterDeviceDocument.NameMinLength and <= CounterDeviceDocument.NameMaxLength)
            .WithMessage($"The name must have {CounterDeviceDocument.NameMinLength} to {CounterDeviceDocument.NameMaxLength} characters.");
    }
}

/// <summary><c>club_api.devices.pairings</c>, <c>club_api.devices.revocations{reason}</c>.</summary>
internal sealed class DeviceMetrics(ClubApiMeter meter)
{
    private readonly Counter<long> _pairings = meter.Meter.CreateCounter<long>("club_api.devices.pairings", description: "Counter devices paired");

    private readonly Counter<long> _revocations = meter.Meter.CreateCounter<long>(
        "club_api.devices.revocations", description: "Counter devices revoked, by reason");

    public void Paired() => _pairings.Add(1);

    public void Revoked(string reason, long count = 1) => _revocations.Add(count, new KeyValuePair<string, object?>("reason", reason));
}

/// <summary>
/// Counter devices (spec 18): the owner issues one-time pairing codes (10 minutes, hash only), a phone proves one and gets its device cookie
/// (at most <see cref="MaxDevices"/> unrevoked per business), and the owner lists and revokes them. A suspended business can't pair, and
/// its devices are revoked by <see cref="BusinessSuspendedHandler"/>.
/// </summary>
internal sealed partial class DevicesService(
    IPairingCodesRepository codes,
    ICounterDevicesRepository devices,
    IBusinessDirectory directory,
    DeviceMetrics metrics,
    TimeProvider timeProvider,
    ILogger<DevicesService> logger)
{
    public const int MaxDevices = 20;
    public const int MaxCodeAttempts = 5;
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);

    public async Task<PairingCodeResponse> CreatePairingCodeAsync(string memberId, CancellationToken cancellationToken)
    {
        var business = await OwnBusinessAsync(memberId, cancellationToken);
        if (!business.Visible)
        {
            throw Suspended();
        }

        var now = StoredTime.UtcNow(timeProvider);
        for (var attempt = 0; attempt < MaxCodeAttempts; attempt++)
        {
            var code = DeviceSecrets.NewPairingCode();
            var document = new PairingCodeDocument
            {
                CodeHash = DeviceSecrets.Hash(DeviceSecrets.NormalizeCode(code)!),
                BusinessId = business.BusinessId,
                CreatedByMemberId = memberId,
                CreatedAt = now,
                ExpiresAt = now + CodeLifetime,
            };
            if (await codes.TryInsertAsync(document, cancellationToken))
            {
                return new PairingCodeResponse(code, Utc(document.ExpiresAt));
            }
        }

        throw new DependencyUnavailableException(ErrorCodes.DependencyUnavailable, "The pairing code couldn't be created. Try again.");
    }

    /// <summary>Pairs a phone with the code; returns the device and the cookie value (shown once, stored hashed).</summary>
    public async Task<(PairedDeviceResponse Device, string Token)> PairAsync(PairDeviceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var now = StoredTime.UtcNow(timeProvider);
        var hash = DeviceSecrets.NormalizeCode(request.Code) is { } normalized ? DeviceSecrets.Hash(normalized) : null;
        var code = hash is null ? null : await codes.FindUsableAsync(hash, now, cancellationToken);
        if (code is null)
        {
            throw InvalidCode();
        }

        var business = await directory.GetVisibleAsync(code.BusinessId, cancellationToken) ?? throw Suspended();
        if (await devices.CountActiveAsync(business.BusinessId, cancellationToken) >= MaxDevices)
        {
            throw new ConflictException(DeviceErrorCodes.DeviceLimitReached, $"The business already has {MaxDevices} paired devices.");
        }

        if (!await codes.TryUseAsync(code.CodeHash, now, cancellationToken))
        {
            throw InvalidCode();
        }

        var token = DeviceSecrets.NewToken();
        var device = new CounterDeviceDocument
        {
            PublicId = Guid.CreateVersion7(timeProvider.GetUtcNow()).ToString(),
            BusinessId = business.BusinessId,
            OwnerMemberId = business.OwnerMemberId,
            Name = request.Name!.Trim(),
            TokenHash = DeviceSecrets.Hash(token),
            PairedAt = now,
            LastSeenAt = now,
        };
        await devices.InsertAsync(device, cancellationToken);
        metrics.Paired();
        LogPaired(logger, device.PublicId, business.BusinessId);
        return (new PairedDeviceResponse(device.PublicId, business.Name), token);
    }

    public async Task<IReadOnlyList<DeviceResponse>> ListAsync(string memberId, CancellationToken cancellationToken)
    {
        var business = await OwnBusinessAsync(memberId, cancellationToken);
        var active = await devices.ListActiveAsync(business.BusinessId, MaxDevices, cancellationToken);
        return [.. active.Select(d => new DeviceResponse(d.PublicId, d.Name, Utc(d.PairedAt), Utc(d.LastSeenAt)))];
    }

    public async Task RevokeAsync(string memberId, string deviceId, CancellationToken cancellationToken)
    {
        var business = await OwnBusinessAsync(memberId, cancellationToken);
        if (!await devices.RevokeAsync(deviceId, business.BusinessId, DeviceRevokedReasons.Owner, StoredTime.UtcNow(timeProvider), cancellationToken))
        {
            throw new NotFoundException(DeviceErrorCodes.DeviceNotFound, "The business has no such paired device.");
        }

        metrics.Revoked(DeviceRevokedReasons.Owner);
        LogRevoked(logger, deviceId, business.BusinessId, DeviceRevokedReasons.Owner);
    }

    public async Task<CurrentDeviceResponse> GetCurrentAsync(CounterDevice device, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        var promotion = await directory.GetVisiblePromotionAsync(device.BusinessId, cancellationToken);
        return new CurrentDeviceResponse(
            device.Name, device.BusinessName, promotion is null ? null : new DevicePromotion(promotion.Title, promotion.ExpiresAt));
    }

    /// <summary>The device unpairs itself ("Desvincular este celular").</summary>
    public async Task UnpairAsync(CounterDevice device, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        if (await devices.RevokeAsync(device.DeviceId, device.BusinessId, DeviceRevokedReasons.Device, StoredTime.UtcNow(timeProvider), cancellationToken))
        {
            metrics.Revoked(DeviceRevokedReasons.Device);
            LogRevoked(logger, device.DeviceId, device.BusinessId, DeviceRevokedReasons.Device);
        }
    }

    /// <summary>Revokes every device of a suspended business (idempotent).</summary>
    public async Task RevokeAllAsync(string businessId, string reason, CancellationToken cancellationToken)
    {
        var count = await devices.RevokeAllAsync(businessId, reason, StoredTime.UtcNow(timeProvider), cancellationToken);
        if (count > 0)
        {
            metrics.Revoked(reason, count);
            LogRevokedAll(logger, count, businessId, reason);
        }
    }

    private async Task<BusinessSummary> OwnBusinessAsync(string memberId, CancellationToken cancellationToken) =>
        await directory.GetByOwnerAsync(memberId, cancellationToken)
            ?? throw new NotFoundException(DeviceErrorCodes.BusinessNotFound, "The member has no business.");

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static NotFoundException InvalidCode() =>
        new(DeviceErrorCodes.InvalidPairingCode, "The pairing code is unknown, expired or already used.");

    private static ConflictException Suspended() =>
        new(DeviceErrorCodes.BusinessSuspended, "The business isn't active, so it can't pair devices.");

    [LoggerMessage(Level = LogLevel.Information, Message = "Counter device paired; DeviceId={DeviceId} BusinessId={BusinessId}")]
    private static partial void LogPaired(ILogger logger, string deviceId, string businessId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Counter device revoked; DeviceId={DeviceId} BusinessId={BusinessId} Reason={Reason}")]
    private static partial void LogRevoked(ILogger logger, string deviceId, string businessId, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Counter devices revoked; Count={Count} BusinessId={BusinessId} Reason={Reason}")]
    private static partial void LogRevokedAll(ILogger logger, long count, string businessId, string reason);
}

/// <summary>A suspended business's counter devices are revoked (spec 18); idempotent.</summary>
internal sealed class BusinessSuspendedHandler(DevicesService service) : IEventHandler<BusinessSuspended>
{
    public Task HandleAsync(BusinessSuspended domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        return service.RevokeAllAsync(domainEvent.BusinessId, DeviceRevokedReasons.BusinessSuspended, cancellationToken);
    }
}
