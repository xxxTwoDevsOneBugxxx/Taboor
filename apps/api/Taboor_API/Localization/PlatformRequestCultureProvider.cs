using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.DependencyInjection;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;

namespace Taboor_API.Localization;

/// <summary>
/// Runtime-aware ASP.NET Core RequestCultureProvider that resolves the platform default
/// language and enforces enabled languages per HTTP request without restarting or
/// mutating global process culture.
/// </summary>
public sealed class PlatformRequestCultureProvider : RequestCultureProvider
{
    public override async Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext)
    {
        LocalizationPlatformSettings settings;
        try
        {
            var service = httpContext.RequestServices.GetService<IPlatformSettingsService>();
            settings = service is not null
                ? await service.GetLocalizationSettingsAsync(httpContext.RequestAborted)
                : LocalizationPlatformSettingsExtensions.CompatibilityFallback;
        }
        catch
        {
            settings = LocalizationPlatformSettingsExtensions.CompatibilityFallback;
        }

        string? explicitEnabled = null;
        var acceptLangs = httpContext.Request.GetTypedHeaders().AcceptLanguage;
        if (acceptLangs is { Count: > 0 })
        {
            foreach (var header in acceptLangs.OrderByDescending(h => h.Quality ?? 1.0))
            {
                var normalized = LocalizationMetadataCatalog.NormalizeSupportedLanguage(header.Value.Value);
                if (normalized is not null && settings.IsLanguageEnabled(normalized))
                {
                    explicitEnabled = normalized;
                    break;
                }
            }
        }

        var resolved = explicitEnabled ?? settings.ResolveEffectiveLanguage();
        return new ProviderCultureResult(resolved, resolved);
    }
}
