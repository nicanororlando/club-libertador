using ClubLibertador.Api.Common;
using ClubLibertador.Api.Modules.Members.Features.Members;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Support;

/// <summary>Seeds and reads members directly in the test database.</summary>
internal static class MembersData
{
    public static IMongoCollection<MemberDocument> Members(this ApiFactory factory) =>
        factory.Database.GetCollection<MemberDocument>(MembersCollections.Members);

    public static async Task<MemberDocument> SeedMemberAsync(
        this ApiFactory factory, Action<MemberDocument>? configure = null, TestIdentity? identity = null)
    {
        identity ??= TestIdentity.NewMember();
        var now = factory.Time.GetUtcNow().UtcDateTime;
        var member = new MemberDocument
        {
            PublicId = Guid.NewGuid().ToString(),
            AuthSubject = identity.Subject,
            Email = identity.Email ?? string.Empty,
            EmailLower = SearchKey.Normalize(identity.Email),
            EmailExact = MemberDocument.ExactKey(identity.Email),
            EmailVerified = identity.EmailVerified ?? false,
            DisplayName = identity.Name ?? string.Empty,
            NameKey = SearchKey.Normalize(identity.Name),
            CreatedAt = now,
            UpdatedAt = now,
        };
        configure?.Invoke(member);
        await factory.Members().InsertOneAsync(member, cancellationToken: TestContext.Current.CancellationToken);
        return member;
    }

    public static Task<MemberDocument> FindMemberAsync(this ApiFactory factory, string memberId) =>
        factory.Members().Find(m => m.PublicId == memberId).SingleAsync(TestContext.Current.CancellationToken);

    public static Task<MemberDocument> FindBySubjectAsync(this ApiFactory factory, string subject) =>
        factory.Members().Find(m => m.AuthSubject == subject).SingleAsync(TestContext.Current.CancellationToken);

    public static T Get<T>(this ApiFactory factory)
        where T : notnull =>
        factory.Services.GetRequiredService<T>();
}
