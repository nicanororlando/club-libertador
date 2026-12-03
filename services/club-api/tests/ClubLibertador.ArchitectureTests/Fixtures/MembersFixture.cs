// Fixture module for ModuleRulesTests: deliberate boundary violations, outside the API assembly.
namespace ClubLibertador.ArchitectureTests.Fixtures.Modules.Members;

public sealed class MemberStore
{
    public string Name { get; set; } = string.Empty;
}

public sealed class MembersUsingBilling
{
    public Billing.Public.InvoiceSummary? Invoice { get; set; }
}
