using ClubLibertador.Api.Infrastructure.Jobs;
using ClubLibertador.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace ClubLibertador.IntegrationTests.Infrastructure;

public sealed class JobLockTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly TimeSpan Lease = TimeSpan.FromSeconds(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TryAcquire_HeldByAnotherOwner_ReturnsFalse()
    {
        var (first, second) = Locks();
        var name = NewName();

        Assert.True(await first.TryAcquireAsync(name, Lease, Ct));
        Assert.False(await second.TryAcquireAsync(name, Lease, Ct));
        Assert.True(await first.TryAcquireAsync(name, Lease, Ct));
    }

    [Fact]
    public async Task TryAcquire_AfterTheLeaseExpires_TakesOver()
    {
        var (first, second) = Locks();
        var name = NewName();
        await first.TryAcquireAsync(name, Lease, Ct);

        factory.Time.Advance(Lease + TimeSpan.FromSeconds(1));

        Assert.True(await second.TryAcquireAsync(name, Lease, Ct));
        Assert.False(await first.TryAcquireAsync(name, Lease, Ct));
    }

    [Fact]
    public async Task Release_LetsAnotherOwnerAcquire()
    {
        var (first, second) = Locks();
        var name = NewName();
        await first.TryAcquireAsync(name, Lease, Ct);

        await second.ReleaseAsync(name, Ct);
        Assert.False(await second.TryAcquireAsync(name, Lease, Ct));

        await first.ReleaseAsync(name, Ct);
        Assert.True(await second.TryAcquireAsync(name, Lease, Ct));
    }

    private (IJobLock First, IJobLock Second) Locks() =>
        (factory.Services.GetRequiredService<IJobLock>(), new MongoJobLock(factory.Database, factory.Time));

    private static string NewName() => $"job-{Guid.NewGuid():N}";
}
