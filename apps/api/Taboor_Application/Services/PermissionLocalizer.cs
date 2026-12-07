using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Security;
using Taboor_Application.Resources;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Services;

public class PermissionLocalizer(IStringLocalizer<PermissionResources> localizer) : IPermissionLocalizer
{
    public string GetDisplayName(PermissionDefinition definition)
    {
        var value = localizer[definition.TranslationKey];
        return value.ResourceNotFound || string.IsNullOrWhiteSpace(value.Value)
            ? definition.Key
            : value.Value;
    }

    public string GetGroupName(PermissionDefinition definition)
    {
        var value = localizer[definition.GroupTranslationKey];
        return value.ResourceNotFound || string.IsNullOrWhiteSpace(value.Value)
            ? definition.Group
            : value.Value;
    }

    public string? GetDescription(PermissionDefinition definition)
    {
        if (string.IsNullOrWhiteSpace(definition.DescriptionTranslationKey))
        {
            return null;
        }

        var value = localizer[definition.DescriptionTranslationKey];
        return value.ResourceNotFound || string.IsNullOrWhiteSpace(value.Value)
            ? null
            : value.Value;
    }

    public string GetMessage(string key, params object[] args)
    {
        var value = args.Length > 0 ? localizer[key, args] : localizer[key];
        return value.ResourceNotFound || string.IsNullOrWhiteSpace(value.Value)
            ? key
            : value.Value;
    }
}
