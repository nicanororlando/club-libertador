// Fixture module for ModuleRulesTests: deliberate boundary violations, outside the API assembly.
namespace ClubLibertador.ArchitectureTests.Fixtures.Modules.Billing;

public sealed class BillingUsingMemberPublic
{
    public Members.Public.MemberSummary? Member { get; set; }
}

public sealed class BillingUsingMemberInternals
{
    public Members.MemberStore? Store { get; set; }
}
