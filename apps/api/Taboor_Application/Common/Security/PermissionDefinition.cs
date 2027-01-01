namespace Taboor_Application.Common.Security;

/// <summary>
/// Immutable metadata definition for a code-defined permission.
/// Translation keys map to backend localization resources (Permissions.resx / Permissions.ar.resx).
/// </summary>
public sealed record PermissionDefinition(
    string Key,
    string Group,
    string TranslationKey,
    string GroupTranslationKey,
    string? DescriptionTranslationKey = null
);
