using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Modules.Catalog.Features.Businesses;
using ClubLibertador.Api.Modules.Catalog.Features.Categories;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using ClubLibertador.Api.Modules.Members.Public;
using FluentValidation;
using Microsoft.Extensions.Time.Testing;
using MongoDB.Driver;
using NSubstitute;

namespace ClubLibertador.UnitTests.Modules.Catalog;

public sealed class BusinessesServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 2, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly IBusinessesRepository _businesses = Substitute.For<IBusinessesRepository>();
    private readonly ICategoriesRepository _categories = Substitute.For<ICategoriesRepository>();
    private readonly ICategoryLocks _locks = Substitute.For<ICategoryLocks>();
    private readonly IEntitlements _entitlements = Substitute.For<IEntitlements>();
    private readonly IPromotionsRepository _promotions = Substitute.For<IPromotionsRepository>();
    private readonly BusinessesService _service;

    public BusinessesServiceTests()
    {
        var unitOfWork = Substitute.For<IMongoUnitOfWork>();
        unitOfWork.RunAsync(default!, default).ReturnsForAnyArgs(call => call.Arg<Func<IClientSessionHandle, Task>>()(Substitute.For<IClientSessionHandle>()));
        _categories.FindAsync("cat-1", Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>())
            .Returns(new CategoryDocument { PublicId = "cat-1", Name = "Restaurantes" });
        _service = new BusinessesService(_businesses, _categories, _locks, _promotions, _entitlements, unitOfWork, new FakeTimeProvider(Now));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Register_StoresTheTrimmedProfileWithTheOwnersPlanEnd()
    {
        _entitlements.GetAsync("m-1", Ct).Returns(new MemberEntitlement("m-1", true, PlanCode.Business, false) { BusinessPlanUntil = DateTime.MaxValue });
        _businesses.TryInsertAsync(default!, default!, Ct).ReturnsForAnyArgs(true);

        var response = await _service.RegisterAsync("m-1", Request(name: "  Panadería San Martín "), Ct);

        Assert.Equal(("Panadería San Martín", "Restaurantes", BusinessStatus.Active, true), (response.Name, response.CategoryName, response.Status, response.Visible));
        Assert.Equal(["MONDAY", "SATURDAY"], response.Hours.Keys);
        await _businesses.Received(1).TryInsertAsync(
            Arg.Is<BusinessDocument>(b => b.OwnerMemberId == "m-1" && b.NameKey == "panaderia san martin" && b.OwnerBusinessPlanUntil == DateTime.MaxValue),
            Arg.Any<IClientSessionHandle>(),
            Arg.Any<CancellationToken>());
        await _locks.Received(1).EnterSharedAsync("cat-1", Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Register_SecondBusiness_Throws409()
    {
        _businesses.FindByOwnerAsync("m-1", Ct).Returns(new BusinessDocument());

        var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.RegisterAsync("m-1", Request(), Ct));

        Assert.Equal(BusinessErrorCodes.AlreadyRegistered, exception.Code);
    }

    [Fact]
    public async Task Register_LosesTheInsertRace_Throws409()
    {
        _businesses.TryInsertAsync(default!, default!, Ct).ReturnsForAnyArgs(false);

        var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.RegisterAsync("m-1", Request(), Ct));

        Assert.Equal(BusinessErrorCodes.AlreadyRegistered, exception.Code);
    }

    [Fact]
    public async Task Register_UnknownCategory_Throws400OnCategoryId()
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(() => _service.RegisterAsync("m-1", Request(categoryId: "missing"), Ct));

        Assert.Equal("CategoryId", Assert.Single(exception.Errors).PropertyName);
        await _businesses.DidNotReceiveWithAnyArgs().TryInsertAsync(default!, default!, Ct);
    }

    [Fact]
    public async Task Update_Suspended_Throws409()
    {
        _businesses.FindByOwnerAsync("m-1", Ct).Returns(new BusinessDocument { Status = BusinessStatus.Suspended });

        var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.UpdateMineAsync("m-1", Request(), Ct));

        Assert.Equal(BusinessErrorCodes.Suspended, exception.Code);
    }

    [Fact]
    public async Task Update_ChangedMeanwhile_Throws409ConcurrentUpdate()
    {
        _businesses.FindByOwnerAsync("m-1", Ct).Returns(new BusinessDocument { PublicId = "b-1", Version = 4 });
        _businesses.UpdateProfileAsync("b-1", 4, Arg.Any<BusinessDocument>(), Arg.Any<DateTime>(), Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>())
            .Returns(false);

        var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.UpdateMineAsync("m-1", Request(), Ct));

        Assert.Equal(BusinessErrorCodes.ConcurrentUpdate, exception.Code);
    }

    [Fact]
    public async Task Update_RewritesTheBusinessOnItsPromotions()
    {
        _businesses.FindByOwnerAsync("m-1", Ct).Returns(new BusinessDocument { PublicId = "b-1", Version = 2, OwnerBusinessPlanUntil = DateTime.MaxValue });
        _businesses.UpdateProfileAsync(default!, default, default!, default, default!, Ct).ReturnsForAnyArgs(true);

        await _service.UpdateMineAsync("m-1", Request(name: "Panadería Nueva"), Ct);

        await _promotions.Received(1).UpdateBusinessAsync(
            "b-1",
            Arg.Is<PromotionBusiness>(b => b.Name == "Panadería Nueva" && b.CategoryName == "Restaurantes" && b.Hours.Count == 2 && !b.Suspended),
            Arg.Any<IClientSessionHandle>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAndUpdate_NoBusiness_Throw404()
    {
        Assert.Equal(BusinessErrorCodes.NotFound, (await Assert.ThrowsAsync<NotFoundException>(() => _service.GetMineAsync("m-1", Ct))).Code);
        Assert.Equal(BusinessErrorCodes.NotFound, (await Assert.ThrowsAsync<NotFoundException>(() => _service.UpdateMineAsync("m-1", Request(), Ct))).Code);
    }

    [Theory]
    [InlineData(BusinessStatus.Active, 1, true)]
    [InlineData(BusinessStatus.Active, -1, false)]
    [InlineData(BusinessStatus.Suspended, 1, false)]
    public void IsVisible_NeedsActiveAndARunningBusinessPlan(BusinessStatus status, int planDays, bool visible) =>
        Assert.Equal(visible, new BusinessDocument { Status = status, OwnerBusinessPlanUntil = Now.UtcDateTime.AddDays(planDays) }.IsVisible(Now.UtcDateTime));

    [Fact]
    public void IsVisible_WithoutBusinessPlan_IsFalse() =>
        Assert.False(new BusinessDocument { Status = BusinessStatus.Active }.IsVisible(Now.UtcDateTime));

    private static BusinessRequest Request(string name = "Panadería", string categoryId = "cat-1") => new(
        name,
        categoryId,
        "Av. San Martín 123",
        "+54 343 491-1234",
        new Dictionary<string, string> { ["SATURDAY"] = "9 a 13", ["MONDAY"] = " 8 a 13 " });
}

public sealed class BusinessRequestValidatorTests
{
    private readonly BusinessRequestValidator _validator = new();

    [Fact]
    public void ValidRequest_Passes() =>
        Assert.True(_validator.Validate(new BusinessRequest("Panadería", "cat-1", "Av. San Martín 1", "(0343) 491-1234", null)).IsValid);

    [Theory]
    [InlineData("A", "cat-1", "Calle 1", "123", "name")]
    [InlineData("Panadería", "", "Calle 1", "123", "categoryId")]
    [InlineData("Panadería", "cat-1", "  ", "123", "address")]
    [InlineData("Panadería", "cat-1", "Calle 1", "abc", "phone")]
    [InlineData("Panadería", "cat-1", "Calle 1", "", "phone")]
    public void InvalidField_Fails(string name, string categoryId, string address, string phone, string field)
    {
        var result = _validator.Validate(new BusinessRequest(name, categoryId, address, phone, null));

        Assert.Equal(field, char.ToLowerInvariant(Assert.Single(result.Errors).PropertyName[0]) + Assert.Single(result.Errors).PropertyName[1..]);
    }

    [Fact]
    public void LongValues_Fail()
    {
        Assert.False(_validator.Validate(new BusinessRequest(new string('x', 81), "c", "a", "1", null)).IsValid);
        Assert.False(_validator.Validate(new BusinessRequest("Pan", "c", new string('x', 161), "1", null)).IsValid);
        Assert.False(_validator.Validate(new BusinessRequest("Pan", "c", "a", new string('1', 31), null)).IsValid);
    }

    [Theory]
    [InlineData("MONDAY", "9 a 13", true)]
    [InlineData("monday", "9 a 13", false)]
    [InlineData("HOLIDAY", "9 a 13", false)]
    [InlineData("SUNDAY", "", false)]
    [InlineData("SUNDAY", "01234567890123456789012345678901234567890", false)]
    public void Hours_AreKeyedByDayWithShortValues(string day, string value, bool valid) =>
        Assert.Equal(valid, _validator.Validate(new BusinessRequest("Pan", "c", "a", "1", new Dictionary<string, string> { [day] = value })).IsValid);
}
