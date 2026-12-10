using Microsoft.Extensions.Localization;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Resources;

namespace Taboor_Application.Resources
{
    public sealed class FeatureResources;
}

namespace Taboor_Application.Features.Features.Common
{
    public interface IFeatureLocalizer
    {
        string GetName(FeatureDefinition definition);
        string GetDescription(FeatureDefinition definition);
        string GetCategory(string category);
        string GetReasonMessage(string reasonCode);
    }

    public sealed class FeatureLocalizer(IStringLocalizer<FeatureResources> localizer) : IFeatureLocalizer
    {
        public string GetName(FeatureDefinition definition)
        {
            var value = localizer[definition.NameResourceKey];
            return value.ResourceNotFound ? definition.Key : value.Value;
        }

        public string GetDescription(FeatureDefinition definition)
        {
            var value = localizer[definition.DescriptionResourceKey];
            return value.ResourceNotFound ? string.Empty : value.Value;
        }

        public string GetCategory(string category)
        {
            var value = localizer[$"Categories.{category}"];
            return value.ResourceNotFound ? category : value.Value;
        }

        public string GetReasonMessage(string reasonCode)
        {
            var value = localizer[$"Reasons.{reasonCode}"];
            return value.ResourceNotFound ? reasonCode : value.Value;
        }
    }
}
