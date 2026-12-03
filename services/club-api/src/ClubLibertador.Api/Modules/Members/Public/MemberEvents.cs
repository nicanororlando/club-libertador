using ClubLibertador.Api.Infrastructure.Outbox;

namespace ClubLibertador.Api.Modules.Members.Public;

/// <summary>A member was created on their first authenticated request.</summary>
public sealed record MemberCreated(string MemberId) : IDomainEvent;

/// <summary>A member's admin role changed; Auth0 <c>app_metadata.admin</c> follows it.</summary>
public sealed record AdminRoleChanged(string MemberId, bool IsAdmin) : IDomainEvent;

/// <summary>The member asked to delete their account; the members module's handler erases their data in every module (spec 10).</summary>
public sealed record MemberDeletionRequested(string MemberId) : IDomainEvent;

/// <summary>The member's account and personal data are gone; only anonymized records remain.</summary>
public sealed record MemberDeleted(string MemberId) : IDomainEvent;
