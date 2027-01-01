using Taboor_Application.Common.Security;

namespace Taboor_Application.ServiceInterfaces;

/// <summary>
/// Provides backend-driven localization for permission metadata and role management messages.
/// </summary>
public interface IPermissionLocalizer
{
    string GetDisplayName(PermissionDefinition definition);
    string GetGroupName(PermissionDefinition definition);
    string? GetDescription(PermissionDefinition definition);
    string GetMessage(string key, params object[] args);
}
