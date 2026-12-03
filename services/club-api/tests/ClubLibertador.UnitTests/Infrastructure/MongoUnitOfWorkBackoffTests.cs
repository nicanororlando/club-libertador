using ClubLibertador.Api.Infrastructure.Mongo;

namespace ClubLibertador.UnitTests.Infrastructure;

public sealed class MongoUnitOfWorkBackoffTests
{
    [Theory]
    [InlineData(1, 0.0, 10)]
    [InlineData(1, 1.0, 20)]
    [InlineData(2, 0.5, 30)]
    [InlineData(3, 0.0, 40)]
    [InlineData(5, 1.0, 320)]
    [InlineData(6, 0.0, 250)]
    [InlineData(20, 1.0, 500)]
    public void Backoff_IsExponentialHalfJitteredAndCapped(int attempt, double jitter, int expectedMilliseconds)
    {
        Assert.Equal(TimeSpan.FromMilliseconds(expectedMilliseconds), MongoUnitOfWork.Backoff(attempt, jitter));
    }

    [Fact]
    public void Backoff_RandomJitter_StaysWithinTheStep()
    {
        for (var attempt = 1; attempt <= MongoUnitOfWork.MaxAttempts; attempt++)
        {
            var wait = MongoUnitOfWork.Backoff(attempt);

            Assert.InRange(wait, MongoUnitOfWork.Backoff(attempt, 0), MongoUnitOfWork.Backoff(attempt, 1));
        }
    }
}
