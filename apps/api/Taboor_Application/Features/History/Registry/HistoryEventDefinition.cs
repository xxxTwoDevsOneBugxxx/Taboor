using Taboor_Domain.Entities;

namespace Taboor_Application.Features.History.Registry;

/// <summary>
/// Metadata definition for a single auditable event in the centralized history registry.
/// </summary>
public sealed record HistoryEventDefinition(
    string EventKey,
    string ActionKey,
    string ModuleKey,
    HistoryScope Scope,
    string DefaultEntityType,
    string? RequiredPermission,
    bool IsViewEvent = false,
    IReadOnlyList<string>? LegacyActions = null
);
