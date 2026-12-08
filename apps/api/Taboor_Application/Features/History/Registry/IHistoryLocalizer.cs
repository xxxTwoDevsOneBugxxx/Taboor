using Taboor_Domain.Entities;

namespace Taboor_Application.Features.History.Registry;

public interface IHistoryLocalizer
{
    string GetEventTitle(string? eventKey, string? fallbackAction = null);
    string GetModuleLabel(string? moduleKey);
    string GetActionLabel(string? actionKey);
    string GetFieldLabel(string fieldKey);
    string GetScopeLabel(HistoryScope scope);
    string GetOutcomeLabel(string? outcome);
    string GetSystemActorLabel();
    string GetSystemResourceLabel(string key);
    string GetSpecialValue(string key);
    IReadOnlySet<string> ResolveMatchingEventKeys(string searchTerm);
    IReadOnlySet<string> ResolveMatchingModuleKeys(string searchTerm);
    IReadOnlySet<string> ResolveMatchingActionKeys(string searchTerm);
}
