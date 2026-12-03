using ClubLibertador.Api.Infrastructure.Mongo;
using ClubLibertador.Api.Modules.Members.Features.Preferences;
using ClubLibertador.Api.Modules.Members.Public;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace ClubLibertador.Api.Modules.Members.Features.Members;

internal static class MembersCollections
{
    public const string Members = "members";
    public const string DeletedSubjects = "deletedSubjects";
    public const string MemberDeletions = "memberDeletions";
}

/// <summary>A member, linked to the Auth0 subject; the public id is the member id everywhere.</summary>
internal sealed class MemberDocument
{
    public const int DisplayNameMaxLength = 60;

    public ObjectId Id { get; set; }

    public string PublicId { get; set; } = string.Empty;

    public string AuthSubject { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    /// <summary>The email lowercased without accents (<see cref="SearchKey"/>), for lookups and prefix search.</summary>
    public string EmailLower { get; set; } = string.Empty;

    /// <summary>
    /// The email lowercased only (<see cref="ExactKey"/>), for identity matches where look-alike addresses must not collide;
    /// missing on members created before <c>members-003-email-exact</c>.
    /// </summary>
    public string? EmailExact { get; set; }

    public bool EmailVerified { get; set; }

    public string DisplayName { get; set; } = string.Empty;

    /// <summary>The display name lowercased without accents; missing on members created before <c>members-002-name-key</c>.</summary>
    public string? NameKey { get; set; }

    public bool IsAdmin { get; set; }

    public SubscriptionState? Subscription { get; set; }

    public bool TrialUsed { get; set; }

    public ComplimentaryAccess? Complimentary { get; set; }

    /// <summary>
    /// The last published <see cref="BusinessEntitlementChanged"/> value (spec 13): until when the member holds a BUSINESS or PREMIUM plan
    /// (<see cref="DateTime.MaxValue"/> while paying, <c>null</c> without one); kept so a change is detected without reading catalog.
    /// </summary>
    public DateTime? BusinessPlanUntil { get; set; }

    /// <summary>When the last applied billing event happened (spec 09); with <see cref="SubscriptionEventSequence"/>, older events are ignored.</summary>
    public DateTime? SubscriptionEventAt { get; set; }

    public long? SubscriptionEventSequence { get; set; }

    /// <summary>Theme, text size, favorite categories and the new-promotions flag (spec 20); absent = defaults.</summary>
    public MemberPreferences? Preferences { get; set; }

    /// <summary>Set by account deletion (spec 10); such members get 401 <c>account_deleted</c>.</summary>
    public DateTime? DeletionRequestedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public long Version { get; set; }

    /// <summary>The exact-match key of an email: trimmed and lowercased, accents kept (<c>"Öwner@X"</c> → <c>"öwner@x"</c>).</summary>
    public static string ExactKey(string? email) => email?.Trim().ToLowerInvariant() ?? string.Empty;
}

public enum SubscriptionStatus
{
    Active,
    PastDue,
    Paused,
    Cancelled,
}

/// <summary>The paid subscription's state, written by the billing events (spec 09).</summary>
internal sealed class SubscriptionState
{
    [BsonSerializer(typeof(UpperSnakeEnumSerializer<SubscriptionStatus>))]
    public SubscriptionStatus Status { get; set; }

    [BsonSerializer(typeof(UpperSnakeEnumSerializer<PlanCode>))]
    public PlanCode Plan { get; set; }

    public DateTime? TrialEndsAt { get; set; }

    public DateTime? PausedUntil { get; set; }

    public DateTime? PaidThrough { get; set; }

    public DateTime? AccessUntil { get; set; }
}

/// <summary>Access granted by an admin without payment (DEC-001).</summary>
internal sealed class ComplimentaryAccess
{
    [BsonSerializer(typeof(UpperSnakeEnumSerializer<PlanCode>))]
    public PlanCode Plan { get; set; }

    public DateTime Until { get; set; }

    /// <summary>The granting admin's member id.</summary>
    public string GrantedBy { get; set; } = string.Empty;
}

/// <summary>A deleted account's subject (spec 10), so a still-valid token can't recreate the member; TTL 31 days.</summary>
internal sealed class DeletedSubjectDocument
{
    public ObjectId Id { get; set; }

    public string AuthSubject { get; set; } = string.Empty;

    public DateTime DeletedAt { get; set; }
}
