using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Observability;
using ClubLibertador.Api.Modules.Catalog.Public;
using ClubLibertador.Api.Modules.Members.Features.Preferences;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.Api.Modules.Notifications.Features.NewPromotions;
using ClubLibertador.Api.Modules.Notifications.Features.Push;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using MongoDB.Driver;
using NSubstitute;

namespace ClubLibertador.UnitTests.Modules.Notifications;

public sealed class NewPromotionNotificationsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 2, 0, 0, TimeSpan.Zero);
    private static readonly PromotionPublished Published = new("p-1", "b-1", "c-1");

    private readonly IMemberAudience _audience = Substitute.For<IMemberAudience>();
    private readonly IBusinessDirectory _directory = Substitute.For<IBusinessDirectory>();
    private readonly IPushSubscriptionsRepository _subscriptions = Substitute.For<IPushSubscriptionsRepository>();
    private readonly INotificationLogRepository _log = Substitute.For<INotificationLogRepository>();
    private readonly IPushSender _sender = Substitute.For<IPushSender>();
    private readonly IPushThrottle _throttle = Substitute.For<IPushThrottle>();

    public NewPromotionNotificationsTests()
    {
        _directory.GetVisibleAsync("b-1", Arg.Any<CancellationToken>()).Returns(new BusinessSummary("b-1", "owner", "Café", true));
        _directory.GetVisiblePromotionAsync("b-1", Arg.Any<CancellationToken>()).Returns(new VisiblePromotion("p-1", "2x1", Now.AddDays(3)));
        _log.TryRecordAsync(default!, default).ReturnsForAnyArgs(true);
        _sender.SendAsync(default!, default!, default).ReturnsForAnyArgs(PushOutcome.Delivered);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Handle_PagesThroughTheAudience_AndSendsToEverySubscription()
    {
        var firstPage = Enumerable.Range(0, PromotionPublishedHandler.BatchSize).Select(i => $"m-{i:000}").ToList();
        _audience.FindNotifiableAsync("c-1", null, PromotionPublishedHandler.BatchSize, Arg.Any<CancellationToken>()).Returns(firstPage);
        _audience.FindNotifiableAsync("c-1", firstPage[^1], PromotionPublishedHandler.BatchSize, Arg.Any<CancellationToken>()).Returns(["m-999"]);
        _subscriptions.ListAsync("m-000", Arg.Any<CancellationToken>()).Returns([Subscription("s-1"), Subscription("s-2")]);
        _subscriptions.ListAsync("m-999", Arg.Any<CancellationToken>()).Returns([Subscription("s-3")]);

        await Handler().HandleAsync(Published, Ct);

        await _sender.Received(3).SendAsync(
            Arg.Any<PushTarget>(), new PushMessage("Café publicó una promoción", "2x1", "/promociones/p-1"), Arg.Any<CancellationToken>());
        await _throttle.Received(3).WaitAsync(Arg.Any<CancellationToken>());
        await _log.Received(1).TryRecordAsync(
            Arg.Is<NotificationLogDocument>(l => l.MemberId == "m-999" && l.Day == "2026-11-30" && l.PromotionId == "p-1"), Arg.Any<CancellationToken>());
        await _subscriptions.Received(1).MarkDeliveredAsync("s-3", Now.UtcDateTime, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_AlreadyNotifiedToday_SendsNothing()
    {
        Audience("m-1");
        _subscriptions.ListAsync("m-1", Arg.Any<CancellationToken>()).Returns([Subscription("s-1")]);
        _log.TryRecordAsync(default!, Ct).ReturnsForAnyArgs(false);

        await Handler().HandleAsync(Published, Ct);

        await _sender.DidNotReceiveWithAnyArgs().SendAsync(default!, default!, Ct);
    }

    [Fact]
    public async Task Handle_MemberWithoutSubscriptions_IsNotLogged()
    {
        Audience("m-1");
        _subscriptions.ListAsync("m-1", Arg.Any<CancellationToken>()).Returns([]);

        await Handler().HandleAsync(Published, Ct);

        await _log.DidNotReceiveWithAnyArgs().TryRecordAsync(default!, Ct);
    }

    [Theory]
    [InlineData("Gone", "delete")]
    [InlineData("Failed", "failed")]
    public async Task Handle_UnsuccessfulSend_DeletesOrCountsTheFailure(string outcome, string expected)
    {
        Audience("m-1");
        _subscriptions.ListAsync("m-1", Arg.Any<CancellationToken>()).Returns([Subscription("s-1")]);
        _sender.SendAsync(default!, default!, Ct).ReturnsForAnyArgs(Enum.Parse<PushOutcome>(outcome));

        await Handler().HandleAsync(Published, Ct);

        await _subscriptions.Received(expected == "delete" ? 1 : 0).DeleteByIdAsync("s-1", Arg.Any<CancellationToken>());
        await _subscriptions.Received(expected == "failed" ? 1 : 0).MarkFailedAsync("s-1", Arg.Any<CancellationToken>());
        await _subscriptions.DidNotReceiveWithAnyArgs().MarkDeliveredAsync(default!, default, Ct);
    }

    [Fact]
    public async Task Handle_ANewerPromotionReplacedIt_NotifiesNobody()
    {
        _directory.GetVisiblePromotionAsync("b-1", Arg.Any<CancellationToken>()).Returns(new VisiblePromotion("p-2", "Otra", Now.AddDays(3)));

        await Handler().HandleAsync(Published, Ct);

        await _audience.DidNotReceiveWithAnyArgs().FindNotifiableAsync(default!, default, default, Ct);
    }

    [Fact]
    public async Task Handle_PushOff_ReadsNothing()
    {
        await Handler(keys: false).HandleAsync(Published, Ct);

        await _directory.DidNotReceiveWithAnyArgs().GetVisibleAsync(default!, Ct);
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(11, false)]
    public void PreferencesValidator_AllowsUpToTenDistinctFavorites(int favorites, bool valid)
    {
        var request = new PreferencesRequest(
            ThemePreference.Dark, TextSizePreference.Large, [.. Enumerable.Range(0, favorites).Select(i => $"c-{i}")], true);

        Assert.Equal(valid, new PreferencesRequestValidator().Validate(request).IsValid);
    }

    [Fact]
    public void PreferencesValidator_RejectsRepeatsBlanksLongIdsUnknownEnumsAndMissingFields()
    {
        var validator = new PreferencesRequestValidator();

        Assert.False(validator.Validate(new PreferencesRequest(ThemePreference.Dark, TextSizePreference.Large, ["a", "a"], true)).IsValid);
        Assert.False(validator.Validate(new PreferencesRequest(ThemePreference.Dark, TextSizePreference.Large, [""], true)).IsValid);
        Assert.False(validator.Validate(new PreferencesRequest(ThemePreference.Dark, TextSizePreference.Large, [new string('a', 65)], true)).IsValid);
        Assert.False(validator.Validate(new PreferencesRequest((ThemePreference)9, TextSizePreference.Large, [], true)).IsValid);
        Assert.Equal(4, validator.Validate(new PreferencesRequest(null, null, null, null)).Errors.Count);
    }

    [Fact]
    public async Task PreferencesService_UnknownMember_Throws404()
    {
        var repository = Substitute.For<IPreferencesRepository>();
        var service = new PreferencesService(repository, new FakeTimeProvider(Now));

        await Assert.ThrowsAsync<NotFoundException>(() => service.SetAsync(
            "m-1", new PreferencesRequest(ThemePreference.Light, TextSizePreference.Normal, [], false), Ct));
    }

    private void Audience(params string[] memberIds) =>
        _audience.FindNotifiableAsync("c-1", null, PromotionPublishedHandler.BatchSize, Arg.Any<CancellationToken>()).Returns(memberIds);

    private static PushSubscriptionDocument Subscription(string id) =>
        new() { PublicId = id, Endpoint = $"https://fcm.googleapis.com/fcm/send/{id}", P256dh = "k", Auth = "a" };

    private PromotionPublishedHandler Handler(bool keys = true)
    {
        var time = new FakeTimeProvider(Now);
        var pair = VapidKeyPair.Generate();
        var host = Substitute.For<IHostEnvironment>();
        host.EnvironmentName.Returns(Environments.Production);
        var options = keys ? new WebPushOptions { PublicKey = pair.PublicKey, PrivateKey = pair.PrivateKey, Subject = "mailto:a@b.c" } : new WebPushOptions();
        var provider = new VapidKeyProvider(Options.Create(options), Substitute.For<IMongoDatabase>(), host, time, NullLogger<VapidKeyProvider>.Instance);
        using var services = new ServiceCollection().AddMetrics().BuildServiceProvider();
        return new PromotionPublishedHandler(
            _audience,
            _directory,
            _subscriptions,
            _log,
            _sender,
            _throttle,
            provider,
            new BusinessTime(time),
            time,
            new NotificationMetrics(new ClubApiMeter(services.GetRequiredService<System.Diagnostics.Metrics.IMeterFactory>())),
            NullLogger<PromotionPublishedHandler>.Instance);
    }
}
