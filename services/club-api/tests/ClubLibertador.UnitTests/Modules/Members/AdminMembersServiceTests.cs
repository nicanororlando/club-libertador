using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Modules.Members.Features.Admin;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Features.Roles;
using ClubLibertador.Api.Modules.Members.Public;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using MongoDB.Driver;
using NSubstitute;

namespace ClubLibertador.UnitTests.Modules.Members;

public sealed class AdminMembersServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 15, 15, 0, 0, TimeSpan.Zero);
    private readonly IMembersRepository _members = Substitute.For<IMembersRepository>();
    private readonly IOutbox _outbox = Substitute.For<IOutbox>();
    private readonly AdminMembersService _service;

    public AdminMembersServiceTests()
    {
        var time = new FakeTimeProvider(Now);
        var audit = new AuditLog(NullLoggerFactory.Instance, new HttpContextAccessor());
        var roles = new AdminRoleService(_members, Substitute.For<IMongoUnitOfWork>(), Substitute.For<IOutbox>(), time, audit);
        var unitOfWork = Substitute.For<IMongoUnitOfWork>();
        unitOfWork.RunAsync(default!, default).ReturnsForAnyArgs(call => call.Arg<Func<IClientSessionHandle, Task>>()(Substitute.For<IClientSessionHandle>()));
        _service = new AdminMembersService(_members, roles, audit, unitOfWork, new BusinessEntitlementSync(_members, _outbox), time);
        _members.SetComplimentaryAsync(default!, default, default!, default, default!, default).ReturnsForAnyArgs(true);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GrantComplimentary_WithoutCurrentAccess_StartsNow()
    {
        Seed(Member());

        await _service.GrantComplimentaryAsync("m-1", new ComplimentaryRequest(1, "BUSINESS"), "admin-1", Ct);

        await _members.Received(1).SetComplimentaryAsync(
            "m-1",
            7,
            Arg.Is<ComplimentaryAccess>(c => c.Plan == PlanCode.Business && c.Until == Now.AddMonths(1).UtcDateTime && c.GrantedBy == "admin-1"),
            Now.UtcDateTime,
            Arg.Any<IClientSessionHandle>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GrantComplimentary_CurrentAccessEndsLater_ExtendsFromItsEnd()
    {
        var currentEnd = new DateTimeOffset(2026, 3, 1, 3, 0, 0, TimeSpan.Zero);
        Seed(Member(m => m.Complimentary = new ComplimentaryAccess { Plan = PlanCode.Customer, Until = currentEnd.UtcDateTime, GrantedBy = "x" }));

        await _service.GrantComplimentaryAsync("m-1", new ComplimentaryRequest(2, "PREMIUM"), "admin-1", Ct);

        await _members.Received(1).SetComplimentaryAsync(
            "m-1", 7, Arg.Is<ComplimentaryAccess>(c => c.Until == new DateTime(2026, 5, 1, 3, 0, 0, DateTimeKind.Utc) && c.Plan == PlanCode.Premium),
            Arg.Any<DateTime>(), Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GrantComplimentary_ExpiredAccess_StartsNow()
    {
        Seed(Member(m => m.Complimentary = new ComplimentaryAccess { Plan = PlanCode.Customer, Until = Now.AddDays(-1).UtcDateTime, GrantedBy = "x" }));

        await _service.GrantComplimentaryAsync("m-1", new ComplimentaryRequest(3, "CUSTOMER"), "admin-1", Ct);

        await _members.Received(1).SetComplimentaryAsync(
            "m-1", 7, Arg.Is<ComplimentaryAccess>(c => c.Until == Now.AddMonths(3).UtcDateTime), Arg.Any<DateTime>(), Arg.Any<IClientSessionHandle>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GrantComplimentary_ConcurrentUpdate_Throws409()
    {
        Seed(Member());
        _members.SetComplimentaryAsync(default!, default, default!, default, default!, Ct).ReturnsForAnyArgs(false);

        var exception = await Assert.ThrowsAsync<ConflictException>(
            () => _service.GrantComplimentaryAsync("m-1", new ComplimentaryRequest(1, "BUSINESS"), "admin-1", Ct));

        Assert.Equal(AdminErrorCodes.ConcurrentUpdate, exception.Code);
    }

    [Fact]
    public async Task GrantComplimentary_UnknownMember_Throws404()
    {
        var exception = await Assert.ThrowsAsync<NotFoundException>(
            () => _service.GrantComplimentaryAsync("missing", new ComplimentaryRequest(1, "BUSINESS"), "admin-1", Ct));

        Assert.Equal(MembersErrorCodes.MemberNotFound, exception.Code);
        await _members.DidNotReceiveWithAnyArgs().SetComplimentaryAsync(default!, default, default!, default, default!, Ct);
    }

    [Fact]
    public async Task GrantComplimentary_UnvalidatedPlan_Throws() =>
        await Assert.ThrowsAsync<ArgumentException>(
            () => SeedThen(() => _service.GrantComplimentaryAsync("m-1", new ComplimentaryRequest(1, "GOLD"), "admin-1", Ct)));

    [Fact]
    public async Task EndComplimentary_NoAccess_Throws404ComplimentaryNotFound()
    {
        Seed(Member());

        var exception = await Assert.ThrowsAsync<NotFoundException>(() => _service.EndComplimentaryAsync("m-1", "admin-1", Ct));

        Assert.Equal(AdminErrorCodes.ComplimentaryNotFound, exception.Code);
    }

    [Fact]
    public async Task EndComplimentary_UnknownMember_Throws404MemberNotFound()
    {
        var exception = await Assert.ThrowsAsync<NotFoundException>(() => _service.EndComplimentaryAsync("missing", "admin-1", Ct));

        Assert.Equal(MembersErrorCodes.MemberNotFound, exception.Code);
    }

    [Fact]
    public async Task RevokeAdmin_OwnRole_Throws409WithoutWriting()
    {
        var exception = await Assert.ThrowsAsync<ConflictException>(() => _service.SetAdminAsync("admin-1", false, "admin-1", Ct));

        Assert.Equal(AdminErrorCodes.CannotRevokeOwnAdmin, exception.Code);
        await _members.DidNotReceiveWithAnyArgs().SetAdminAsync(default!, default, default, default!, Ct);
    }

    [Fact]
    public async Task SetAdmin_UnknownMember_Throws404() =>
        Assert.Equal(
            MembersErrorCodes.MemberNotFound,
            (await Assert.ThrowsAsync<NotFoundException>(() => _service.SetAdminAsync("missing", true, "admin-1", Ct))).Code);

    [Fact]
    public void ToSummary_MapsEntitlementAndDates()
    {
        var member = Member(m =>
        {
            m.Subscription = new SubscriptionState { Status = SubscriptionStatus.Cancelled, Plan = PlanCode.Customer, AccessUntil = Now.AddDays(1).UtcDateTime };
            m.Complimentary = new ComplimentaryAccess { Plan = PlanCode.Business, Until = Now.AddDays(-1).UtcDateTime, GrantedBy = "x" };
        });

        var summary = AdminMemberMapper.ToSummary(member, Now);

        Assert.Equal(PlanCode.Customer, summary.Plan);
        Assert.True(summary.Entitled);
        Assert.Equal(SubscriptionStatus.Cancelled, summary.SubscriptionStatus);
        Assert.Equal(Now.AddDays(-1), summary.ComplimentaryUntil);
        Assert.Equal(TimeSpan.Zero, summary.CreatedAt.Offset);
    }

    private async Task SeedThen(Func<Task> action)
    {
        Seed(Member());
        await action();
    }

    private void Seed(MemberDocument member) =>
        _members.FindByIdAsync(member.PublicId, Arg.Any<CancellationToken>()).Returns(member);

    private static MemberDocument Member(Action<MemberDocument>? configure = null)
    {
        var member = new MemberDocument
        {
            PublicId = "m-1",
            AuthSubject = "auth0|m-1",
            Email = "m1@example.test",
            DisplayName = "Uno",
            Version = 7,
            CreatedAt = Now.AddYears(-1).UtcDateTime,
        };
        configure?.Invoke(member);
        return member;
    }
}

public sealed class AdminValidatorsTests
{
    private readonly AdminMemberSearchValidator _search = new();
    private readonly ComplimentaryRequestValidator _complimentary = new();

    [Theory]
    [InlineData(null, null)]
    [InlineData("ana", "NONE")]
    [InlineData("ana", "PAST_DUE")]
    [InlineData("ana", "COMPLIMENTARY")]
    public void Search_Valid(string? q, string? status) => Assert.True(_search.Validate(new AdminMemberSearch(q, status)).IsValid);

    [Fact]
    public void Search_QueryOver100_IsInvalid() =>
        Assert.Equal("Q", Assert.Single(_search.Validate(new AdminMemberSearch(new string('a', 101), null)).Errors).PropertyName);

    [Theory]
    [InlineData("GOLD")]
    [InlineData("active")]
    [InlineData("")]
    public void Search_UnknownStatus_IsInvalid(string status) =>
        Assert.Equal("Status", Assert.Single(_search.Validate(new AdminMemberSearch(null, status)).Errors).PropertyName);

    [Theory]
    [InlineData(1, "CUSTOMER")]
    [InlineData(24, "PREMIUM")]
    public void Complimentary_Valid(int months, string plan) =>
        Assert.True(_complimentary.Validate(new ComplimentaryRequest(months, plan)).IsValid);

    [Theory]
    [InlineData(0, "BUSINESS", "Months")]
    [InlineData(25, "BUSINESS", "Months")]
    [InlineData(null, "BUSINESS", "Months")]
    [InlineData(3, "GOLD", "Plan")]
    [InlineData(3, "business", "Plan")]
    [InlineData(3, null, "Plan")]
    public void Complimentary_Invalid(int? months, string? plan, string field) =>
        Assert.Equal(field, Assert.Single(_complimentary.Validate(new ComplimentaryRequest(months, plan)).Errors).PropertyName);
}
