using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ClubLibertador.Api.Common;
using ClubLibertador.Api.Infrastructure.Auth;
using ClubLibertador.Api.Modules.Members.Features.Members;
using ClubLibertador.Api.Modules.Members.Features.Preferences;
using ClubLibertador.Api.Modules.Members.Public;
using ClubLibertador.IntegrationTests.Support;
using MongoDB.Bson;
using MongoDB.Driver;

namespace ClubLibertador.IntegrationTests.Members;

public sealed class PreferencesTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly Uri Preferences = new(PreferencesEndpoints.Path, UriKind.Relative);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Get_NeverSaved_ReturnsTheDefaults()
    {
        var (client, _) = await MemberAsync();

        var preferences = await ApiJson.ContentAsync<PreferencesResponse>(await client.GetAsync(Preferences, Ct));

        Assert.Equal((ThemePreference.System, TextSizePreference.Normal, false), (preferences.Theme, preferences.TextSize, preferences.NotifyNewPromotions));
        Assert.Empty(preferences.FavoriteCategoryIds);
    }

    [Fact]
    public async Task Put_ReplacesThePreferences_AndGetReturnsThemInOrder()
    {
        var (client, member) = await MemberAsync();
        var body = new { theme = "DARK", textSize = "LARGE", favoriteCategoryIds = new[] { "cat-b", "cat-a" }, notifyNewPromotions = true };

        var response = await client.PutAsJsonAsync(Preferences, body, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var read = await ApiJson.ContentAsync<PreferencesResponse>(await client.GetAsync(Preferences, Ct));
        Assert.Equal((ThemePreference.Dark, TextSizePreference.Large, true), (read.Theme, read.TextSize, read.NotifyNewPromotions));
        Assert.Equal(["cat-b", "cat-a"], read.FavoriteCategoryIds);
        var raw = await factory.Database.GetCollection<BsonDocument>("members").Find(new BsonDocument("publicId", member.PublicId)).SingleAsync(Ct);
        Assert.Equal("DARK", raw["preferences"]["theme"].AsString);
        Assert.Equal("LARGE", raw["preferences"]["textSize"].AsString);
    }

    [Fact]
    public async Task Put_ElevenFavorites_Returns400OnFavoriteCategoryIds()
    {
        var (client, _) = await MemberAsync();
        var body = new { theme = "LIGHT", textSize = "NORMAL", favoriteCategoryIds = Enumerable.Range(0, 11).Select(i => $"c{i}"), notifyNewPromotions = false };

        var error = await HttpAssert.ErrorAsync(await client.PutAsJsonAsync(Preferences, body, Ct), HttpStatusCode.BadRequest, ErrorCodes.InvalidField);

        Assert.Equal("favoriteCategoryIds", error.Errors[0].Field);
    }

    [Fact]
    public async Task Put_UnknownTheme_OrMissingFields_Returns400()
    {
        var (client, _) = await MemberAsync();

        var unknown = await client.PutAsJsonAsync(
            Preferences, new { theme = "SEPIA", textSize = "NORMAL", favoriteCategoryIds = Array.Empty<string>(), notifyNewPromotions = false }, Ct);
        var missing = await client.PutAsJsonAsync(Preferences, new { theme = "DARK" }, Ct);

        await HttpAssert.ErrorAsync(unknown, HttpStatusCode.BadRequest, ErrorCodes.InvalidRequest);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        var errors = (await missing.Content.ReadFromJsonAsync<ApiErrorResponse>(Ct))!.Errors;
        Assert.All(errors, e => Assert.Equal(ErrorCodes.InvalidField, e.Code));
        Assert.Equal(["favoriteCategoryIds", "notifyNewPromotions", "textSize"], errors.Select(e => e.Field).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Routes_Anonymous_Return401_AndUnverified_Return403()
    {
        await HttpAssert.ErrorAsync(await factory.CreateClient().GetAsync(Preferences, Ct), HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
        var unverified = TestIdentity.NewMember(emailVerified: false);
        await factory.SeedMemberAsync(identity: unverified);

        await HttpAssert.ErrorAsync(
            await factory.CreateClientAs(unverified).GetAsync(Preferences, Ct), HttpStatusCode.Forbidden, AccessCodes.EmailNotVerified);
    }

    [Fact]
    public async Task Export_IncludesThePreferences()
    {
        var (client, _) = await MemberAsync();
        await client.PutAsJsonAsync(
            Preferences, new { theme = "DARK", textSize = "NORMAL", favoriteCategoryIds = new List<string> { "cat-1" }, notifyNewPromotions = true }, Ct);

        var export = JsonNode.Parse(await (await client.GetAsync(new Uri("/api/v1/users/me/export", UriKind.Relative), Ct)).Content.ReadAsStringAsync(Ct))!;

        Assert.Equal("DARK", export["sections"]!["members"]!["preferences"]!["theme"]!.GetValue<string>());
    }

    [Fact]
    public async Task Audience_ReturnsOnlyEntitledMembersWithTheFavoriteAndNotificationsOn_PagedById()
    {
        var category = Guid.NewGuid().ToString();
        var now = factory.Time.GetUtcNow().UtcDateTime;
        var expected = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            expected.Add((await SeedAsync(category, notify: true, m => m.Subscription = Active())).PublicId);
        }

        expected.Add((await SeedAsync(category, notify: true, m => m.Complimentary = new ComplimentaryAccess { Plan = PlanCode.Customer, Until = now.AddDays(3) })).PublicId);
        expected.Add((await SeedAsync(category, notify: true, m => m.Subscription = Active(SubscriptionStatus.Cancelled, accessUntil: now.AddDays(1)))).PublicId);
        await SeedAsync(category, notify: false, m => m.Subscription = Active());
        await SeedAsync(Guid.NewGuid().ToString(), notify: true, m => m.Subscription = Active());
        await SeedAsync(category, notify: true, m => m.Subscription = Active(SubscriptionStatus.Paused));
        await SeedAsync(category, notify: true, m => m.Subscription = Active(SubscriptionStatus.Cancelled, accessUntil: now.AddDays(-1)));
        await SeedAsync(category, notify: true, m => m.Complimentary = new ComplimentaryAccess { Plan = PlanCode.Customer, Until = now.AddDays(-1) });
        await SeedAsync(category, notify: true, m => (m.Subscription, m.DeletionRequestedAt) = (Active(), now));
        var audience = factory.Get<IMemberAudience>();

        var first = await audience.FindNotifiableAsync(category, null, 3, Ct);
        var second = await audience.FindNotifiableAsync(category, first[^1], 3, Ct);

        Assert.Equal(expected.Order(StringComparer.Ordinal), [.. first, .. second]);
        Assert.Equal(2, second.Count);
    }

    [Fact]
    public async Task Indexes_IncludeTheAudienceIndex()
    {
        _ = factory.Server;
        var indexes = await (await factory.Database.GetCollection<BsonDocument>("members").Indexes.ListAsync(Ct)).ToListAsync(Ct);

        Assert.Contains("favoriteCategoryIds_notifyNewPromotions_publicId", indexes.Select(i => i["name"].AsString));
    }

    private async Task<(HttpClient Client, MemberDocument Member)> MemberAsync()
    {
        var identity = TestIdentity.NewMember();
        var member = await factory.SeedMemberAsync(identity: identity);
        return (factory.CreateClientAs(identity), member);
    }

    private Task<MemberDocument> SeedAsync(string favorite, bool notify, Action<MemberDocument> configure) =>
        factory.SeedMemberAsync(m =>
        {
            m.Preferences = new MemberPreferences { FavoriteCategoryIds = ["other", favorite], NotifyNewPromotions = notify };
            configure(m);
        });

    private static SubscriptionState Active(SubscriptionStatus status = SubscriptionStatus.Active, DateTime? accessUntil = null) =>
        new() { Status = status, Plan = PlanCode.Customer, AccessUntil = accessUntil };
}
