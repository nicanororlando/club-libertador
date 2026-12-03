using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Jobs;
using ClubLibertador.Api.Infrastructure.Media;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;

namespace ClubLibertador.Api.Modules.Catalog.Features.Promotions;

/// <summary>Ends every active promotion past its expiry (spec 14), daily at 00:10 business time under a job lock.</summary>
internal sealed partial class PromotionJobs(
    IPromotionsRepository promotions, IJobLock jobLock, TimeProvider timeProvider, ILogger<PromotionJobs> logger)
{
    public const string EndExpiredLock = "catalog-end-promotions";
    public static readonly TimeOnly EndExpiredAt = new(0, 10);
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(10);

    /// <summary>How many promotions ended, or <c>null</c> when another instance runs the job.</summary>
    public async Task<long?> EndExpiredAsync(CancellationToken cancellationToken)
    {
        if (!await jobLock.TryAcquireAsync(EndExpiredLock, Lease, CancellationToken.None))
        {
            return null;
        }

        try
        {
            var ended = await promotions.EndExpiredAsync(timeProvider.GetUtcNow().UtcDateTime, cancellationToken);
            LogEnded(logger, ended);
            return ended;
        }
        finally
        {
            await jobLock.ReleaseAsync(EndExpiredLock, CancellationToken.None);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Promotions end job ran; Count={Count}")]
    private static partial void LogEnded(ILogger logger, long count);
}

/// <summary>Runs <see cref="PromotionJobs"/> at 00:10 business time.</summary>
internal sealed partial class PromotionJobsHostedService(PromotionJobs jobs, TimeProvider timeProvider, ILogger<PromotionJobsHostedService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var now = timeProvider.GetUtcNow();
            await Task.Delay(BusinessTime.NextRun(now, PromotionJobs.EndExpiredAt) - now, timeProvider, stoppingToken);
            try
            {
                await jobs.EndExpiredAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Promotions end job failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}

/// <summary>
/// Seed (spec 14): one active promotion, with a generated sample image (the business's initial on a solid color, <see cref="PlaceholderImage"/>),
/// for every seeded business: the demo accounts' (comercio, premium) and the synthetic ones. Skips businesses that already have a current one.
/// </summary>
internal sealed class PromotionsSeedContributor(
    PromotionsService service,
    IPromotionsRepository promotions,
    IBusinessesRepository businesses,
    IImageStorage storage) : ISeedContributor
{
    private static readonly (string Title, string Description)[] Offers =
    [
        ("20% de descuento en toda la compra", "Mostrá tu credencial y llevate un 20% de descuento en toda la compra. No acumulable con otras promociones."),
        ("2x1 en productos seleccionados", "Llevá dos y pagá uno en los productos marcados en el local."),
        ("15% pagando en efectivo", "Un 15% de descuento abonando en efectivo, todos los días."),
        ("Regalo con tu compra", "Con compras desde $10.000 te llevás un regalo sorpresa."),
        ("10% en tu primera compra del mes", "Cada mes, tu primera compra tiene un 10% de descuento."),
        ("3 cuotas sin interés", "Pagá en 3 cuotas sin interés con todas las tarjetas bancarias."),
        ("25% los martes", "Todos los martes, 25% de descuento presentando tu credencial."),
        ("Envío sin cargo", "Envío a domicilio sin cargo dentro de Libertador San Martín."),
        ("Café de cortesía", "Te invitamos un café mientras esperás tu pedido."),
        ("30% en la segunda unidad", "Llevando dos unidades del mismo producto, la segunda tiene un 30% de descuento."),
    ];

    private static readonly (byte R, byte G, byte B)[] Colors =
    [
        (0x1E, 0x5A, 0x8C), (0xB4, 0x45, 0x2C), (0x2F, 0x7D, 0x4F), (0x7A, 0x3E, 0x9D), (0xC2, 0x7C, 0x0E),
        (0x0F, 0x76, 0x6E), (0x9F, 0x1D, 0x52), (0x4A, 0x55, 0x68), (0x6B, 0x8E, 0x23), (0x8B, 0x4C, 0x39),
    ];

    public string Name => "promotions";

    public int Order => SeedOrder.Promotions;

    public int Version => 1;

    public async Task<int> SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var created = 0;
        var index = 0;
        foreach (var owner in Owners(context))
        {
            if (await businesses.FindByOwnerAsync(owner, cancellationToken) is not { Status: BusinessStatus.Active } business)
            {
                continue;
            }

            if (await PublishAsync(business, index, context.Now, cancellationToken))
            {
                created++;
            }

            index++;
        }

        return created;
    }

    private static IEnumerable<string> Owners(SeedContext context)
    {
        string?[] demo = [context.GetId(DemoAccounts.MemberKey(DemoAccounts.Comercio)), context.GetId(DemoAccounts.MemberKey(DemoAccounts.Premium))];
        var synthetic = Enumerable.Range(1, BusinessesSeedContributor.MaxSyntheticMembers).Select(n => context.GetId($"member:seed|{n}"));
        return demo.Concat(synthetic).OfType<string>().Distinct(StringComparer.Ordinal);
    }

    private async Task<bool> PublishAsync(BusinessDocument business, int index, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (await promotions.FindLatestAsync(business.PublicId, cancellationToken) is { } existing && existing.IsCurrent(now.UtcDateTime))
        {
            return false;
        }

        var (title, description) = Offers[index % Offers.Length];
        var created = await service.CreateAsync(
            business.OwnerMemberId, new PromotionRequest(title, description, now.AddDays(30 + (index * 15 % 120))), cancellationToken);
        var promotion = (await promotions.FindAsync(created.Id, cancellationToken))!;
        var image = PlaceholderImage.Png(SearchKey.Normalize(business.Name), Colors[index % Colors.Length]);
        var stored = await storage.UploadAsync(service.NewStorageId(promotion.PublicId), image, cancellationToken);
        await service.AttachImageAsync(promotion, stored, PromotionEditor.Owner, cancellationToken);
        return true;
    }
}
