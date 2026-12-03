using ClubLibertador.Api.Infrastructure.Outbox;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Features.Roles;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using NSubstitute;

namespace ClubLibertador.IntegrationTests.Members;

public sealed class ManualDispatchFactory : ApiFactory
{
    public ManualDispatchFactory() => WithoutHostedService<OutboxBackgroundService>();
}

public sealed class AdminRoleTests(ManualDispatchFactory factory) : IClassFixture<ManualDispatchFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private AdminRoleService Roles => factory.Get<AdminRoleService>();

    [Fact]
    public async Task Grant_SetsTheFlagWritesTheEventAndAudits()
    {
        var member = await factory.SeedMemberAsync();

        Assert.True(await Roles.SetAsync(member.PublicId, isAdmin: true, "actor-1", Ct));

        var stored = await factory.FindMemberAsync(member.PublicId);
        Assert.True(stored.IsAdmin);
        Assert.Equal(member.Version + 1, stored.Version);
        Assert.Equal(1, await CountEventsAsync(member.PublicId, isAdmin: true));
        var audit = Assert.Single(factory.Logs.InCategory(AuditLog.Category), e => Equals(e.State["TargetMemberId"], member.PublicId));
        Assert.Equal(AuditActions.AdminRoleGranted, audit.State["Action"]);
        Assert.Equal("actor-1", audit.State["ActorMemberId"]);
        Assert.Equal("none", audit.State["CorrelationId"]);
    }

    [Fact]
    public async Task Revoke_ClearsTheFlagAndWritesTheEvent()
    {
        var member = await factory.SeedMemberAsync(m => m.IsAdmin = true);

        Assert.True(await Roles.SetAsync(member.PublicId, isAdmin: false, "actor-1", Ct));

        Assert.False((await factory.FindMemberAsync(member.PublicId)).IsAdmin);
        Assert.Equal(1, await CountEventsAsync(member.PublicId, isAdmin: false));
        Assert.Contains(
            factory.Logs.InCategory(AuditLog.Category),
            e => Equals(e.State["TargetMemberId"], member.PublicId) && Equals(e.State["Action"], AuditActions.AdminRoleRevoked));
    }

    [Fact]
    public async Task Set_UnknownMember_ReturnsFalseWithoutEvent()
    {
        var memberId = Guid.NewGuid().ToString();

        Assert.False(await Roles.SetAsync(memberId, isAdmin: true, "actor-1", Ct));

        Assert.Equal(0, await CountEventsAsync(memberId, isAdmin: true));
    }

    [Fact]
    public async Task Dispatch_AdminRoleChanged_SetsAppMetadataInAuth0()
    {
        var member = await factory.SeedMemberAsync();
        await Roles.SetAsync(member.PublicId, isAdmin: true, "actor-1", Ct);

        await factory.Get<OutboxDispatcher>().DispatchPendingAsync(Ct);

        await factory.Auth0.Received(1).SetAdminAsync(member.AuthSubject, true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handler_UsesTheCurrentFlagNotTheEvent()
    {
        var member = await factory.SeedMemberAsync(m => m.IsAdmin = false);
        await using var scope = factory.Services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<AdminRoleChangedHandler>();

        await handler.HandleAsync(new AdminRoleChanged(member.PublicId, IsAdmin: true), Ct);

        await factory.Auth0.Received(1).SetAdminAsync(member.AuthSubject, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handler_UnknownMemberOrAuth0User_CompletesWithoutError()
    {
        var member = await factory.SeedMemberAsync();
        factory.Auth0.SetAdminAsync(member.AuthSubject, Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(false);
        await using var scope = factory.Services.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<AdminRoleChangedHandler>();

        await handler.HandleAsync(new AdminRoleChanged(Guid.NewGuid().ToString(), true), Ct);
        await handler.HandleAsync(new AdminRoleChanged(member.PublicId, true), Ct);

        await factory.Auth0.Received(1).SetAdminAsync(member.AuthSubject, Arg.Any<bool>(), Arg.Any<CancellationToken>());
    }

    private Task<long> CountEventsAsync(string memberId, bool isAdmin) =>
        factory.Database.GetCollection<BsonDocument>("outbox").CountDocumentsAsync(
            new BsonDocument { ["type"] = nameof(AdminRoleChanged), ["payload.memberId"] = memberId, ["payload.isAdmin"] = isAdmin },
            cancellationToken: Ct);
}

public sealed class AdminBootstrapTests
{
    private const string BootstrapEmail = "Owner@Example.TEST";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RunOnce_VerifiedMemberWithTheEmail_BecomesAdmin()
    {
        await using var factory = await StartAsync(BootstrapEmail);
        var owner = await factory.SeedMemberAsync(identity: new TestIdentity("auth0|owner", "owner@example.test"));

        var granted = await Job(factory).RunOnceAsync(Ct);

        Assert.Equal(owner.PublicId, granted);
        Assert.True((await factory.FindMemberAsync(owner.PublicId)).IsAdmin);
        var audit = Assert.Single(factory.Logs.InCategory(AuditLog.Category));
        Assert.Equal(AuditLog.SystemActor, audit.State["ActorMemberId"]);
        Assert.DoesNotContain("owner@example.test", audit.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Null(await Job(factory).RunOnceAsync(Ct));
    }

    [Fact]
    public async Task RunOnce_MemberNotVerified_GrantsNothing()
    {
        await using var factory = await StartAsync(BootstrapEmail);
        var owner = await factory.SeedMemberAsync(identity: new TestIdentity("auth0|owner", "owner@example.test", EmailVerified: false));

        Assert.Null(await Job(factory).RunOnceAsync(Ct));
        Assert.False((await factory.FindMemberAsync(owner.PublicId)).IsAdmin);
    }

    [Fact]
    public async Task RunOnce_AnAdminExists_GrantsNothing()
    {
        await using var factory = await StartAsync(BootstrapEmail);
        await factory.SeedMemberAsync(m => m.IsAdmin = true);
        var owner = await factory.SeedMemberAsync(identity: new TestIdentity("auth0|owner", "owner@example.test"));

        Assert.Null(await Job(factory).RunOnceAsync(Ct));
        Assert.False((await factory.FindMemberAsync(owner.PublicId)).IsAdmin);
    }

    [Fact]
    public async Task RunOnce_LookAlikeAccentedEmail_GrantsNothing()
    {
        await using var factory = await StartAsync(BootstrapEmail);
        var lookAlike = await factory.SeedMemberAsync(identity: new TestIdentity("auth0|look-alike", "öwner@example.test"));

        Assert.Null(await Job(factory).RunOnceAsync(Ct));
        Assert.False((await factory.FindMemberAsync(lookAlike.PublicId)).IsAdmin);
    }

    [Fact]
    public async Task RunOnce_TwoVerifiedMembersWithTheEmail_GrantsNothingAndWarnsWithIdsOnly()
    {
        await using var factory = await StartAsync(BootstrapEmail);
        var first = await factory.SeedMemberAsync(identity: new TestIdentity("auth0|owner-1", "owner@example.test"));
        var second = await factory.SeedMemberAsync(identity: new TestIdentity("auth0|owner-2", "OWNER@example.test"));

        Assert.Null(await Job(factory).RunOnceAsync(Ct));

        Assert.False((await factory.FindMemberAsync(first.PublicId)).IsAdmin);
        Assert.False((await factory.FindMemberAsync(second.PublicId)).IsAdmin);
        var warning = Assert.Single(factory.Logs.InCategory(typeof(AdminBootstrapJob).FullName!), e => e.Level == LogLevel.Warning);
        Assert.Contains(first.PublicId, warning.Message, StringComparison.Ordinal);
        Assert.Contains(second.PublicId, warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("owner@example.test", warning.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task EmailExactMigration_BackfillsTheLowercasedEmail()
    {
        await using var factory = await StartAsync(email: null);
        var members = factory.Database.GetCollection<BsonDocument>(MembersCollections.Members);
        var id = Guid.NewGuid().ToString();
        await members.InsertOneAsync(
            new BsonDocument { ["publicId"] = id, ["authSubject"] = $"auth0|{id}", ["email"] = "Öwner@Example.TEST", ["isAdmin"] = false },
            cancellationToken: Ct);

        var migration = new EmailExactMigration();
        await migration.UpAsync(factory.Database, Ct);
        await migration.UpAsync(factory.Database, Ct);

        Assert.Equal("members-003-email-exact", migration.Id);
        Assert.Equal("öwner@example.test", (await members.Find(new BsonDocument("publicId", id)).SingleAsync(Ct))["emailExact"].AsString);
    }

    [Fact]
    public async Task RunOnce_WithoutBootstrapEmail_DoesNothing()
    {
        await using var factory = await StartAsync(email: null);
        await factory.SeedMemberAsync(identity: new TestIdentity("auth0|owner", "owner@example.test"));

        Assert.Null(await Job(factory).RunOnceAsync(Ct));
    }

    [Fact]
    public async Task RunOnce_LockHeldByAnotherInstance_DoesNothing()
    {
        await using var factory = await StartAsync(BootstrapEmail);
        var owner = await factory.SeedMemberAsync(identity: new TestIdentity("auth0|owner", "owner@example.test"));
        await factory.Database.GetCollection<BsonDocument>("jobLocks").UpdateOneAsync(
            new BsonDocument("name", AdminBootstrapJob.LockName),
            new BsonDocument("$set", new BsonDocument
            {
                ["owner"] = "another-instance",
                ["lockedUntil"] = factory.Time.GetUtcNow().AddMinutes(5).UtcDateTime,
            }),
            new UpdateOptions { IsUpsert = true },
            Ct);

        Assert.Null(await Job(factory).RunOnceAsync(Ct));
        Assert.False((await factory.FindMemberAsync(owner.PublicId)).IsAdmin);
    }

    private static AdminBootstrapJob Job(ApiFactory factory) => ActivatorUtilities.CreateInstance<AdminBootstrapJob>(factory.Services);

    private static async Task<ApiFactory> StartAsync(string? email)
    {
        var factory = new ApiFactory().WithoutHostedService<AdminBootstrapJob>();
        if (email is not null)
        {
            factory.WithSetting("Members:BootstrapAdminEmail", email);
        }

        await factory.InitializeAsync();
        _ = factory.Server;
        return factory;
    }
}
