using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Modules.Catalog.Features.Categories;
using ClubLibertador.Api.Modules.Catalog.Features.Promotions;
using Microsoft.Extensions.Time.Testing;
using MongoDB.Driver;
using NSubstitute;

namespace ClubLibertador.UnitTests.Modules.Catalog;

public sealed class CategoriesServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly ICategoriesRepository _categories = Substitute.For<ICategoriesRepository>();
    private readonly IPromotionsRepository _promotions = Substitute.For<IPromotionsRepository>();
    private readonly ICategoryLocks _locks = Substitute.For<ICategoryLocks>();
    private readonly CategoriesService _service;

    public CategoriesServiceTests()
    {
        var unitOfWork = Substitute.For<IMongoUnitOfWork>();
        unitOfWork.RunAsync(default!, default).ReturnsForAnyArgs(call => call.Arg<Func<IClientSessionHandle, Task>>()(Substitute.For<IClientSessionHandle>()));
        _service = new CategoriesService(_categories, _locks, _promotions, unitOfWork, new FakeTimeProvider(Now));
        _categories.FindAsync("c-1", Arg.Any<CancellationToken>())
            .Returns(new CategoryDocument { PublicId = "c-1", Name = "Salud", SortOrder = 40, Version = 3 });
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_TrimsTheNameAndStoresTheSearchKey()
    {
        _categories.InsertAsync(default!, Ct).ReturnsForAnyArgs(CategoryWriteResult.Done);

        var created = await _service.CreateAsync(new CategoryRequest("  Ópticas ", 15), Ct);

        Assert.Equal(("Ópticas", 15), (created.Name, created.SortOrder));
        await _categories.Received(1).InsertAsync(
            Arg.Is<CategoryDocument>(c => c.NameKey == "opticas" && c.Code == c.PublicId && c.PublicId == created.Id && c.CreatedAt == Now.UtcDateTime),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_NameTaken_Throws409()
    {
        _categories.InsertAsync(default!, Ct).ReturnsForAnyArgs(CategoryWriteResult.NameTaken);

        var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.CreateAsync(new CategoryRequest("Salud", 1), Ct));

        Assert.Equal(CategoryErrorCodes.NameTaken, exception.Code);
    }

    [Theory]
    [InlineData(nameof(CategoryWriteResult.NameTaken), CategoryErrorCodes.NameTaken)]
    [InlineData(nameof(CategoryWriteResult.Conflict), CategoryErrorCodes.ConcurrentUpdate)]
    public async Task Update_WriteFails_Throws409WithTheReason(string result, string code)
    {
        _categories.UpdateAsync("c-1", 3, "Bienestar", 45, Now.UtcDateTime, Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>())
            .Returns(Enum.Parse<CategoryWriteResult>(result));

        var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.UpdateAsync("c-1", new CategoryRequest(" Bienestar ", 45), Ct));

        Assert.Equal(code, exception.Code);
    }

    [Fact]
    public async Task Update_UsesTheVersionItRead()
    {
        _categories.UpdateAsync(default!, default, default!, default, default, default!, Ct).ReturnsForAnyArgs(CategoryWriteResult.Done);

        var updated = await _service.UpdateAsync("c-1", new CategoryRequest("Bienestar", 45), Ct);

        Assert.Equal(new CategoryResponse("c-1", "Bienestar", 45), updated);
        await _categories.Received(1).UpdateAsync("c-1", 3, "Bienestar", 45, Now.UtcDateTime, Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>());
        await _promotions.Received(1).SetCategoryNameAsync("c-1", "Bienestar", Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>());
        await _locks.Received(1).EnterExclusiveAsync("c-1", Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateOrDelete_Unknown_Throws404()
    {
        var update = await Assert.ThrowsAsync<NotFoundException>(() => _service.UpdateAsync("c-9", new CategoryRequest("X1", 1), Ct));
        var delete = await Assert.ThrowsAsync<NotFoundException>(() => _service.DeleteAsync("c-9", Ct));

        Assert.Equal((CategoryErrorCodes.NotFound, CategoryErrorCodes.NotFound), (update.Code, delete.Code));
    }

    [Fact]
    public async Task Delete_InUse_Throws409WithoutDeleting()
    {
        _categories.IsInUseAsync("c-1", Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>()).Returns(true);

        var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.DeleteAsync("c-1", Ct));

        Assert.Equal(CategoryErrorCodes.InUse, exception.Code);
        await _categories.DidNotReceiveWithAnyArgs().DeleteAsync(default!, default, default!, Ct);
    }

    [Fact]
    public async Task Delete_ChangedMeanwhile_Throws409()
    {
        _categories.DeleteAsync("c-1", 3, Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>()).Returns(false);

        var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.DeleteAsync("c-1", Ct));

        Assert.Equal(CategoryErrorCodes.ConcurrentUpdate, exception.Code);
    }

    [Fact]
    public async Task Delete_Unused_DeletesAtTheVersionItRead()
    {
        _categories.DeleteAsync("c-1", 3, Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>()).Returns(true);

        await _service.DeleteAsync("c-1", Ct);

        await _categories.Received(1).DeleteAsync("c-1", 3, Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>());
        Received.InOrder(() =>
        {
            _locks.EnterExclusiveAsync("c-1", Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>());
            _categories.IsInUseAsync("c-1", Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>());
            _categories.DeleteAsync("c-1", 3, Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>());
            _locks.RemoveAsync("c-1", Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>());
        });
    }

    [Theory]
    [InlineData("Mascotas", 0, true)]
    [InlineData("Ab", 999, true)]
    [InlineData(" A ", 10, false)]
    [InlineData(null, 10, false)]
    [InlineData("Mascotas", null, false)]
    [InlineData("Mascotas", 1000, false)]
    [InlineData("Mascotas", -1, false)]
    public void Validator_Rules(string? name, int? sortOrder, bool valid) =>
        Assert.Equal(valid, new CategoryRequestValidator().Validate(new CategoryRequest(name, sortOrder)).IsValid);

    [Fact]
    public void Validator_NameOver40_IsRejected() =>
        Assert.False(new CategoryRequestValidator().Validate(new CategoryRequest(new string('a', 41), 1)).IsValid);

    [Fact]
    public void Defaults_AreTenWithStableIdsEveryTenPositions()
    {
        var documents = CategoryDefaults.Documents(Now.UtcDateTime);

        Assert.Equal(10, documents.Count);
        Assert.Equal(Enumerable.Range(1, 10).Select(i => i * 10), documents.Select(d => d.SortOrder));
        Assert.Equal(documents.Select(d => d.PublicId), CategoryDefaults.Documents(Now.UtcDateTime).Select(d => d.PublicId));
        Assert.Equal(10, documents.Select(d => d.PublicId).Distinct().Count());
        Assert.Equal("ferreterias", documents.Single(d => d.Name == "Ferreterías").NameKey);
    }
}
