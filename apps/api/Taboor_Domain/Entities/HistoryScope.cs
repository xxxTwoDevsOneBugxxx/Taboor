namespace Taboor_Domain.Entities;

/// <summary>
/// Isolates history visibility between platform administration and tenant workspaces.
/// Ambiguous legacy records are marked Unknown and excluded from platform visibility
/// until their scope can be safely established.
/// </summary>
public enum HistoryScope
{
    Unknown = 0,
    Platform = 1,
    Tenant = 2
}
