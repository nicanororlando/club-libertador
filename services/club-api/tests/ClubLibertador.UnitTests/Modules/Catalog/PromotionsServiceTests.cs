using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Media;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Observability;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;
using ClubLibertador.Api.Modules.Catalog.Features.Categories;
using ClubLibertador.Api.Modules.Catalog.Features.Discovery;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using ClubLibertador.Api.Modules.Catalog.Public;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MongoDB.Driver;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace ClubLibertador.UnitTests.Modules.Catalog;

public sealed class PromotionsServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 4, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly IPromotionsRepository _promotions = Substitute.For<IPromotionsRepository>();
    private readonly IImageUploadsRepository _uploads = Substitute.For<IImageUploadsRepository>();
    private readonly IBusinessesRepository _businesses = Substitute.For<IBusinessesRepository>();
    private readonly ICategoriesRepository _categories = Substitute.For<ICategoriesRepository>();
    private readonly IImageStorage _storage = Substitute.For<IImageStorage>();
    private readonly IOutbox _outbox = Substitute.For<IOutbox>();
    private readonly IMongoUnitOfWork _unitOfWork = Substitute.For<IMongoUnitOfWork>();
    private readonly PromotionsService _service;
    private readonly BusinessDocument _business = new()
    {
        PublicId = "b-1",
        OwnerMemberId = "m-1",
        Name = "Panadería",
        CategoryId = "cat-1",
        Status = BusinessStatus.Active,
        OwnerBusinessPlanUntil = DateTime.MaxValue,
    };

    public PromotionsServiceTests()
    {
        _unitOfWork.RunAsync(default!, Ct).ReturnsForAnyArgs(call => call.Arg<Func<IClientSessionHandle, Task>>()(Substitute.For<IClientSessionHandle>()));
        _businesses.FindByOwnerAsync("m-1", Arg.Any<CancellationToken>()).Returns(_business);
        _businesses.TouchActiveAsync("b-1", Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>()).Returns(_business);
        _categories.FindAsync("cat-1", Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>())
            .Returns(new CategoryDocument { PublicId = "cat-1", Name = "Restaurantes" });
        _promotions.TryInsertAsync(default!, default!, Ct).ReturnsForAnyArgs(true);
        _promotions.SetImageAsync(default!, default, default!, default, default, default!, Ct).ReturnsForAnyArgs(true);
        _promotions.MarkDeletedAsync(default!, default, default, default!, Ct).ReturnsForAnyArgs(true);
        _promotions.UpdateContentAsync(default!, default, default, default!, Ct).ReturnsForAnyArgs(true);
        _storage.Folder.Returns("clublibertador/test");
        _storage.DeliveryUrl(Arg.Any<string>(), Arg.Any<int>()).Returns(call => $"https://img/{call.ArgAt<int>(1)}/{call.ArgAt<string>(0)}");
        _uploads.TryUseAsync(default!, default, Ct).ReturnsForAnyArgs(true);
        _service = new PromotionsService(
            _promotions, _uploads, _businesses, _categories, Substitute.For<ICategoryLocks>(), _storage, _outbox, _unitOfWork, new FakeTimeProvider(Now), NullLogger<PromotionsService>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_DenormalizesTheBusiness_EndsAnExpiredOne_AndPublishesTheEvent()
    {
        var created = await _service.CreateAsync("m-1", Request(" Medialunas "), Ct);

        Assert.Equal(("Medialunas", PromotionStatus.Active), (created.Title, created.Status));
        await _promotions.Received(1).EndIfExpiredAsync("b-1", Now.UtcDateTime, Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>());
        await _promotions.Received(1).TryInsertAsync(
            Arg.Is<PromotionDocument>(p => p.Business.CategoryName == "Restaurantes" && p.SearchText == "medialunas panaderia" && p.OwnerMemberId == "m-1"),
            Arg.Any<IClientSessionHandle>(),
            Arg.Any<CancellationToken>());
        await _outbox.Received(1).AddAsync(new PromotionPublished(created.Id, "b-1", "cat-1"), Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_SecondActive_Throws409WithoutPublishing()
    {
        _promotions.TryInsertAsync(default!, default!, Ct).ReturnsForAnyArgs(false);

        var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.CreateAsync("m-1", Request(), Ct));

        Assert.Equal(PromotionErrorCodes.AlreadyActive, exception.Code);
        await _outbox.DidNotReceiveWithAnyArgs().AddAsync<PromotionPublished>(default!, default!, Ct);
    }

    [Fact]
    public async Task Create_SuspendedMeanwhile_TouchingTheParentThrows409()
    {
        _businesses.TouchActiveAsync("b-1", Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>()).Returns((BusinessDocument?)null);

        var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.CreateAsync("m-1", Request(), Ct));

        Assert.Equal(BusinessErrorCodes.Suspended, exception.Code);
        await _promotions.DidNotReceiveWithAnyArgs().TryInsertAsync(default!, default!, Ct);
    }

    [Fact]
    public async Task Create_WriteConflictsAfterRetries_Throws409()
    {
        var conflict = new DependencyUnavailableException(MongoUnitOfWork.BusyCode);
        var unitOfWork = Substitute.For<IMongoUnitOfWork>();
        unitOfWork.RunAsync(default!, Ct).ThrowsAsyncForAnyArgs(conflict);
        var service = new PromotionsService(
            _promotions, _uploads, _businesses, _categories, Substitute.For<ICategoryLocks>(), _storage, _outbox, unitOfWork, new FakeTimeProvider(Now), NullLogger<PromotionsService>.Instance);

        var create = await Assert.ThrowsAsync<ConflictException>(() => service.CreateAsync("m-1", Request(), Ct));
        _promotions.FindLatestAsync("b-1", Arg.Any<CancellationToken>()).Returns(Current());
        var update = await Assert.ThrowsAsync<ConflictException>(() => service.UpdateAsync("m-1", Request(), Ct));

        Assert.Equal((PromotionErrorCodes.AlreadyActive, PromotionErrorCodes.ConcurrentUpdate), (create.Code, update.Code));
    }

    [Fact]
    public async Task Writes_NoBusiness_Throw404_AndSuspendedThrow409()
    {
        Assert.Equal(BusinessErrorCodes.NotFound, (await Assert.ThrowsAsync<NotFoundException>(() => _service.CreateAsync("m-9", Request(), Ct))).Code);
        _business.Status = BusinessStatus.Suspended;
        Assert.Equal(BusinessErrorCodes.Suspended, (await Assert.ThrowsAsync<ConflictException>(() => _service.CreateAsync("m-1", Request(), Ct))).Code);
        Assert.Equal(BusinessErrorCodes.Suspended, (await Assert.ThrowsAsync<ConflictException>(() => _service.DeleteAsync("m-1", Ct))).Code);
    }

    [Fact]
    public async Task Get_ExpiredActive_ShowsEnded_AndNoneThrows404()
    {
        Assert.Equal(PromotionErrorCodes.NotFound, (await Assert.ThrowsAsync<NotFoundException>(() => _service.GetMineAsync("m-1", Ct))).Code);
        _promotions.FindLatestAsync("b-1", Arg.Any<CancellationToken>()).Returns(Current(p => p.ExpiresAt = Now.UtcDateTime));

        Assert.Equal(PromotionStatus.Ended, (await _service.GetMineAsync("m-1", Ct)).Status);
        Assert.Equal(PromotionErrorCodes.NotFound, (await Assert.ThrowsAsync<NotFoundException>(() => _service.UpdateAsync("m-1", Request(), Ct))).Code);
    }

    [Fact]
    public async Task Update_ChangedMeanwhile_Throws409ConcurrentUpdate()
    {
        _promotions.FindLatestAsync("b-1", Arg.Any<CancellationToken>()).Returns(Current());
        _promotions.UpdateContentAsync(default!, default, default, default!, Ct).ReturnsForAnyArgs(false);

        var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.UpdateAsync("m-1", Request(), Ct));

        Assert.Equal(PromotionErrorCodes.ConcurrentUpdate, exception.Code);
    }

    [Fact]
    public async Task Delete_RemovesTheImage_AndAStorageOutageIsOnlyLogged()
    {
        _promotions.FindLatestAsync("b-1", Arg.Any<CancellationToken>()).Returns(Current(p => p.Image = new PromotionImage { StorageId = "img-1" }));
        _storage.DeleteAsync("img-1", Arg.Any<CancellationToken>()).ThrowsAsync(MediaErrorCodes.StorageUnavailable());

        await _service.DeleteAsync("m-1", Ct);

        await _promotions.Received(1).MarkDeletedAsync("p-1", 3, Now.UtcDateTime, Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>());
        await _storage.Received(1).DeleteAsync("img-1", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ticket_RecordsTheStorageIdForThisBusinessAndPromotion()
    {
        _promotions.FindLatestAsync("b-1", Arg.Any<CancellationToken>()).Returns(Current());
        _storage.CreateUploadTicket(Arg.Any<string>(), Now).Returns(call => new UploadTicket("u", new Dictionary<string, string> { ["public_id"] = call.Arg<string>() }, Now));

        var ticket = await _service.CreateUploadTicketAsync("m-1", Ct);

        Assert.StartsWith("clublibertador/test/promotions/p-1-", ticket.Fields["public_id"], StringComparison.Ordinal);
        await _uploads.Received(1).InsertAsync(
            Arg.Is<ImageUploadDocument>(u => u.StorageId == ticket.Fields["public_id"] && u.BusinessId == "b-1" && u.PromotionId == "p-1" && u.IssuedAt == Now.UtcDateTime),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("b-2", "p-1", false, 0)]
    [InlineData("b-1", "p-2", false, 0)]
    [InlineData("b-1", "p-1", true, 0)]
    [InlineData("b-1", "p-1", false, 15)]
    public async Task Confirm_TicketNotValidForThisPromotion_Throws400(string businessId, string promotionId, bool used, int minutesAgo)
    {
        _promotions.FindLatestAsync("b-1", Arg.Any<CancellationToken>()).Returns(Current());
        _uploads.FindAsync("s-1", Arg.Any<CancellationToken>()).Returns(new ImageUploadDocument
        {
            StorageId = "s-1",
            BusinessId = businessId,
            PromotionId = promotionId,
            IssuedAt = Now.UtcDateTime.AddMinutes(-minutesAgo),
            UsedAt = used ? Now.UtcDateTime : null,
        });

        var exception = await Assert.ThrowsAsync<BadRequestException>(() => _service.ConfirmImageAsync("m-1", "s-1", Ct));

        Assert.Equal(MediaErrorCodes.InvalidImage, exception.Code);
        await _storage.DidNotReceiveWithAnyArgs().FindAsync(default!, Ct);
    }

    [Fact]
    public async Task Confirm_RejectedImage_IsDeleted_AndTheTicketStaysUnused()
    {
        ValidTicket();
        _storage.FindAsync("s-1", Arg.Any<CancellationToken>()).Returns(new StoredImage("s-1", "jpg", 1000, 1600, 1200));

        await Assert.ThrowsAsync<BadRequestException>(() => _service.ConfirmImageAsync("m-1", "s-1", Ct));

        await _storage.Received(1).DeleteAsync("s-1", Arg.Any<CancellationToken>());
        await _uploads.DidNotReceiveWithAnyArgs().TryUseAsync(default!, default, Ct);
    }

    [Fact]
    public async Task Confirm_NothingUploadedOrTicketRaced_Throws400()
    {
        ValidTicket();
        await Assert.ThrowsAsync<BadRequestException>(() => _service.ConfirmImageAsync("m-1", "s-1", Ct));
        _storage.FindAsync("s-1", Arg.Any<CancellationToken>()).Returns(new StoredImage("s-1", "jpg", 1000, 1600, 900));
        _uploads.TryUseAsync(default!, default, Ct).ReturnsForAnyArgs(false);

        await Assert.ThrowsAsync<BadRequestException>(() => _service.ConfirmImageAsync("m-1", "s-1", Ct));

        await _promotions.DidNotReceiveWithAnyArgs().SetImageAsync(default!, default, default!, default, default, default!, Ct);
    }

    [Fact]
    public async Task Confirm_AttachesTheImage_AndDeletesThePreviousOne()
    {
        ValidTicket(p => p.Image = new PromotionImage { StorageId = "old" });
        _storage.FindAsync("s-1", Arg.Any<CancellationToken>()).Returns(new StoredImage("s-1", "webp", 1000, 1600, 900));

        var response = await _service.ConfirmImageAsync("m-1", "s-1", Ct);

        Assert.Equal("https://img/1200/s-1", response.ImageUrl);
        await _promotions.Received(1).SetImageAsync(
            "p-1", 3, Arg.Is<PromotionImage>(i => i.StorageId == "s-1" && i.Width == 1600 && i.Url == "https://img/1200/s-1"), false, Now.UtcDateTime, Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>());
        await _storage.Received(1).DeleteAsync("old", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Confirm_PromotionChangedMeanwhile_DeletesTheNewImageAndThrows409()
    {
        ValidTicket(p => p.Image = new PromotionImage { StorageId = "old" });
        _storage.FindAsync("s-1", Arg.Any<CancellationToken>()).Returns(new StoredImage("s-1", "jpg", 1000, 1600, 900));
        _promotions.SetImageAsync(default!, default, default!, default, default, default!, Ct).ReturnsForAnyArgs(false);

        var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.ConfirmImageAsync("m-1", "s-1", Ct));

        Assert.Equal(PromotionErrorCodes.ConcurrentUpdate, exception.Code);
        await _storage.Received(1).DeleteAsync("s-1", Arg.Any<CancellationToken>());
        await _storage.DidNotReceive().DeleteAsync("old", Arg.Any<CancellationToken>());
    }

    private void ValidTicket(Action<PromotionDocument>? configure = null)
    {
        _promotions.FindLatestAsync("b-1", Arg.Any<CancellationToken>()).Returns(Current(configure));
        _uploads.FindAsync("s-1", Arg.Any<CancellationToken>())
            .Returns(new ImageUploadDocument { StorageId = "s-1", BusinessId = "b-1", PromotionId = "p-1", IssuedAt = Now.UtcDateTime.AddMinutes(-14) });
    }

    private static PromotionDocument Current(Action<PromotionDocument>? configure = null)
    {
        var promotion = new PromotionDocument
        {
            PublicId = "p-1",
            BusinessId = "b-1",
            Title = "Promo",
            Status = PromotionStatus.Active,
            ExpiresAt = Now.UtcDateTime.AddDays(5),
            Business = new PromotionBusiness { Name = "Panadería" },
            Version = 3,
        };
        configure?.Invoke(promotion);
        return promotion;
    }

    private static PromotionRequest Request(string title = "Promo") => new(title, " Descripción ", Now.AddDays(30));
}

public sealed class PromotionRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 4, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly PromotionRequestValidator _validator = new(new FakeTimeProvider(Now));

    [Theory]
    [InlineData("Pan", "", 1, true)]
    [InlineData("  P  ", "d", 1, false)]
    [InlineData("Promo", null, 1, false)]
    [InlineData("Promo", "d", 0, false)]
    [InlineData("Promo", "d", 365, true)]
    [InlineData("Promo", "d", 366, false)]
    public void Validator_TitleDescriptionAndExpiry(string title, string? description, int days, bool valid) =>
        Assert.Equal(valid, _validator.Validate(new PromotionRequest(title, description, Now.AddDays(days))).IsValid);

    [Fact]
    public void Validator_LongValuesAndMissingExpiry_Fail()
    {
        Assert.False(_validator.Validate(new PromotionRequest(new string('t', 81), "d", Now.AddDays(1))).IsValid);
        Assert.False(_validator.Validate(new PromotionRequest("Promo", new string('d', 1001), Now.AddDays(1))).IsValid);
        Assert.False(_validator.Validate(new PromotionRequest("Promo", "d", null)).IsValid);
        Assert.False(new PromotionImageRequestValidator().Validate(new PromotionImageRequest(new string('s', 201))).IsValid);
        Assert.True(new PromotionImageRequestValidator().Validate(new PromotionImageRequest("s")).IsValid);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("NONE", true)]
    [InlineData("ONCE_PER_DAY", true)]
    [InlineData("ONCE_PER_PROMOTION", true)]
    [InlineData("once_per_day", false)]
    [InlineData("WEEKLY", false)]
    public void Validator_RedemptionLimit_IsOptionalAndOneOfTheNames(string? limit, bool valid) =>
        Assert.Equal(valid, _validator.Validate(new PromotionRequest("Promo", "d", Now.AddDays(1), limit)).IsValid);

    [Theory]
    [InlineData(PromotionStatus.Active, 1, false, 1, true)]
    [InlineData(PromotionStatus.Active, 0, false, 1, false)]
    [InlineData(PromotionStatus.Active, 1, true, 1, false)]
    [InlineData(PromotionStatus.Active, 1, false, 0, false)]
    [InlineData(PromotionStatus.Ended, 1, false, 1, false)]
    [InlineData(PromotionStatus.Deleted, 1, false, 1, false)]
    public void IsVisible_ActiveNotExpiredNotSuspendedWithARunningPlan(PromotionStatus status, int expiryDays, bool suspended, int planDays, bool visible)
    {
        var now = Now.UtcDateTime;
        var promotion = new PromotionDocument
        {
            Status = status,
            ExpiresAt = now.AddDays(expiryDays),
            Business = new PromotionBusiness { Suspended = suspended, OwnerBusinessPlanUntil = now.AddDays(planDays) },
        };

        Assert.Equal(visible, promotion.IsVisible(now));
    }

    [Theory]
    [InlineData("  Panadería   ÑANDÚ ", "panaderia nandu")]
    [InlineData("\t", null)]
    [InlineData(null, null)]
    public void NormalizeQuery_LowercasesStripsAccentsAndCollapsesSpaces(string? q, string? expected) =>
        Assert.Equal(expected, DiscoveryService.NormalizeQuery(q));

    [Fact]
    public async Task Detail_ViewCountFailure_IsLoggedAndTheDetailStillReturns()
    {
        var promotions = Substitute.For<IPromotionsRepository>();
        promotions.FindVisibleAsync("p-1", Now.UtcDateTime, Arg.Any<CancellationToken>()).Returns(new PromotionDocument
        {
            PublicId = "p-1",
            Description = new string('d', 200),
            ExpiresAt = Now.UtcDateTime.AddDays(1),
            ViewCount = 7,
        });
        promotions.IncrementViewsAsync("p-1", Arg.Any<CancellationToken>()).ThrowsAsync(new TimeoutException());
        using var services = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var service = new DiscoveryService(
            promotions,
            Substitute.For<IImageStorage>(),
            new DiscoveryMetrics(new ClubApiMeter(services.GetRequiredService<System.Diagnostics.Metrics.IMeterFactory>())),
            new FakeTimeProvider(Now),
            NullLogger<DiscoveryService>.Instance);

        var detail = await service.GetAsync("p-1", TestContext.Current.CancellationToken);

        Assert.Equal((7L, 200, (string?)null), (detail.ViewCount, detail.Description.Length, detail.ImageUrl));
    }
}
