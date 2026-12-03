using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Infrastructure.Seed;
using ClubLibertador.Api.Modules.Members.Features.Account;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Features.Seed;
using ClubLibertador.Api.Modules.Members.Public;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MongoDB.Driver;
using NSubstitute;

namespace ClubLibertador.UnitTests.Modules.Members;

public sealed class AccountDeletionServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 2, 1, 10, 0, 0, TimeSpan.Zero);
    private readonly IMembersRepository _members = Substitute.For<IMembersRepository>();
    private readonly IMemberDeletionsRepository _deletions = Substitute.For<IMemberDeletionsRepository>();
    private readonly IOutbox _outbox = Substitute.For<IOutbox>();
    private readonly AccountDeletionService _service;

    public AccountDeletionServiceTests()
    {
        var unitOfWork = Substitute.For<IMongoUnitOfWork>();
        unitOfWork.RunAsync(default!, default).ReturnsForAnyArgs(call => call.Arg<Func<IClientSessionHandle, Task>>()(Substitute.For<IClientSessionHandle>()));
        _service = new AccountDeletionService(
            _members, _deletions, unitOfWork, _outbox, new FakeTimeProvider(Now), NullLogger<AccountDeletionService>.Instance);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("eliminar")]
    [InlineData(" ELIMINAR")]
    public async Task Request_WithoutTheExactConfirmation_Throws400AndChangesNothing(string? confirm)
    {
        var request = confirm is null ? null : new DeleteAccountRequest(confirm);

        var exception = await Assert.ThrowsAsync<BadRequestException>(() => _service.RequestAsync("m-1", "auth0|1", request, Ct));

        Assert.Equal(AccountErrorCodes.ConfirmationRequired, exception.Code);
        await _members.DidNotReceiveWithAnyArgs().MarkDeletionRequestedAsync(default!, default, default!, Ct);
    }

    [Fact]
    public async Task Request_AlreadyMarked_Throws409WithoutRecordOrEvent()
    {
        _members.MarkDeletionRequestedAsync("m-1", Now.UtcDateTime, Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>()).Returns(false);

        var exception = await Assert.ThrowsAsync<ConflictException>(
            () => _service.RequestAsync("m-1", "auth0|1", new DeleteAccountRequest("ELIMINAR"), Ct));

        Assert.Equal(AccountErrorCodes.DeletionInProgress, exception.Code);
        await _deletions.DidNotReceiveWithAnyArgs().InsertAsync(default!, default!, Ct);
        await _outbox.DidNotReceiveWithAnyArgs().AddAsync<MemberDeletionRequested>(default!, default!, Ct);
    }

    [Fact]
    public async Task Request_Confirmed_MarksRecordsAndPublishesInOneTransaction()
    {
        _members.MarkDeletionRequestedAsync("m-1", Now.UtcDateTime, Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>()).Returns(true);

        await _service.RequestAsync("m-1", "auth0|1", new DeleteAccountRequest("ELIMINAR"), Ct);

        await _deletions.Received(1).InsertAsync(
            Arg.Is<MemberDeletionDocument>(d => d.MemberId == "m-1" && d.AuthSubject == "auth0|1" && d.RequestedAt == Now.UtcDateTime && d.Steps.Count == 0),
            Arg.Any<IClientSessionHandle>(),
            Arg.Any<CancellationToken>());
        await _outbox.Received(1).AddAsync(new MemberDeletionRequested("m-1"), Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Exporter_AggregatesEverySourceByName_SkippingEmptyOnes()
    {
        var exporter = new PersonalDataExporter(
            [Source("redemption", null), Source("members", "m"), Source("billing", "b")], new FakeTimeProvider(Now));

        var export = await exporter.ExportAsync("m-1", Ct);

        Assert.Equal(Now, export.GeneratedAt);
        Assert.Equal(["billing", "members"], export.Sections.Keys);
        Assert.Equal("b", export.Sections["billing"]);
    }

    private static IPersonalDataSource Source(string name, object? data)
    {
        var source = Substitute.For<IPersonalDataSource>();
        source.Name.Returns(name);
        source.ExportAsync("m-1", Arg.Any<CancellationToken>()).Returns(data);
        return source;
    }
}

public sealed class MembersSeedDataTests
{
    private static readonly DateTimeOffset Now = new(2026, 2, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Synthetic_SameSeed_GivesTheSameMembers()
    {
        var first = MembersSeedData.Synthetic(new Random(SeedContext.FixedSeed), Now);
        var second = MembersSeedData.Synthetic(new Random(SeedContext.FixedSeed), Now);

        Assert.Equal(MembersSeedData.SyntheticCount, first.Count);
        Assert.Equal(
            first.Select(m => (m.PublicId, m.AuthSubject, m.Email, m.DisplayName, m.Subscription?.Status, m.Complimentary?.Plan)),
            second.Select(m => (m.PublicId, m.AuthSubject, m.Email, m.DisplayName, m.Subscription?.Status, m.Complimentary?.Plan)));
    }

    [Fact]
    public void Synthetic_UsesExampleDotComAndSeedSubjectsOnly()
    {
        var members = MembersSeedData.Synthetic(new Random(SeedContext.FixedSeed), Now);

        Assert.All(members, m =>
        {
            Assert.StartsWith(MembersSeedData.SubjectPrefix, m.AuthSubject, StringComparison.Ordinal);
            Assert.EndsWith("@example.com", m.Email, StringComparison.Ordinal);
            Assert.Equal(m.Email, SearchKey.Normalize(m.Email));
            Assert.True(m.EmailVerified);
        });
        Assert.Equal(members.Count, members.Select(m => m.Email).Distinct().Count());
    }

    [Theory]
    [InlineData("socio", PlanCode.Customer)]
    [InlineData("comercio", PlanCode.Business)]
    [InlineData("premium", PlanCode.Premium)]
    [InlineData("admin", null)]
    [InlineData("nuevo", null)]
    public void Demo_GivesEachAccountItsPlan(string key, PlanCode? plan)
    {
        var account = DemoAccounts.All.Single(a => a.Key == key);

        var member = MembersSeedData.Demo(account, "dev|x", Now);

        Assert.Equal((account.Email, "dev|x", true), (member.Email, member.AuthSubject, member.EmailVerified));
        Assert.Equal(plan, member.Subscription?.Plan);
        Assert.Equal(plan is null ? null : SubscriptionStatus.Active, member.Subscription?.Status);
        Assert.Equal(plan is not null, member.TrialUsed);
    }
}
