using Microsoft.Extensions.Localization;
using Taboor_Application.Resources;

namespace Taboor_Application.Resources
{
    public sealed class ReportResources;
}

namespace Taboor_Application.Features.Reports.Common
{
    public interface IReportLocalizer
    {
        string Get(string key);
        string Format(string key, params object[] args);
        bool IsRtl { get; }
    }

    public sealed class ReportLocalizer(IStringLocalizer<ReportResources> localizer) : IReportLocalizer
    {
        public bool IsRtl => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName
            .Equals("ar", StringComparison.OrdinalIgnoreCase);

        public string Get(string key)
        {
            var value = localizer[key];
            return value.ResourceNotFound ? key : value.Value;
        }

        public string Format(string key, params object[] args)
        {
            var value = localizer[key, args];
            return value.ResourceNotFound ? key : value.Value;
        }
    }
}
