namespace ClubLibertador.Api.Common;

/// <summary>
/// A module's share of a member's personal data, for account export and deletion.
/// Each module that stores personal data registers one implementation.
/// </summary>
public interface IPersonalDataSource
{
    /// <summary>A stable name for the section in the export, for example <c>members</c>.</summary>
    string Name { get; }

    /// <summary>The member's data held by the module, or <c>null</c> when it holds none.</summary>
    Task<object?> ExportAsync(string memberId, CancellationToken cancellationToken);

    /// <summary>Deletes or anonymizes the member's data; idempotent.</summary>
    Task EraseAsync(string memberId, CancellationToken cancellationToken);
}
