using Taboor_Application.Features.Settings.General;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Resources;
using Taboor_Application.ServiceInterfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using System.Globalization;
using System.Net;

namespace Taboor_Application.Services
{
    /// <summary>
    /// Service for generating email templates restyled with the Taboor brand palette:
    /// dark teal #1D5358 (brand), amber #EFA253 (accent), white #FFFFFF, off-white #F7F5EC.
    /// Texts are localized via SharedResources (resx: English + Arabic) and enriched with
    /// configured Platform General Settings (platform name, logo, support contact, copyright).
    /// </summary>
    public class EmailTemplateService : IEmailTemplateService
    {
        private readonly IStringLocalizer<SharedResources> _localizer;
        private readonly IPlatformSettingsService? _platformSettingsService;
        private readonly IConfiguration? _configuration;

        /// <summary>
        /// Initializes a new instance of the <see cref="EmailTemplateService"/> class.
        /// </summary>
        public EmailTemplateService(
            IStringLocalizer<SharedResources> localizer,
            IPlatformSettingsService? platformSettingsService = null,
            IConfiguration? configuration = null)
        {
            _localizer = localizer ?? throw new ArgumentNullException(nameof(localizer));
            _platformSettingsService = platformSettingsService;
            _configuration = configuration;
        }

        private sealed record EmailBrandingContext(
            string PlatformName,
            string EncodedPlatformName,
            string? AbsoluteLogoUrl,
            string? SupportEmail,
            string? OfficialWebsite,
            string EncodedCopyright);

        private EmailBrandingContext ResolveEmailBranding(string language)
        {
            var isArabic = string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase);
            if (_platformSettingsService is null)
            {
                var defaultName = isArabic ? GeneralSettingsDefaults.PlatformNameAr : GeneralSettingsDefaults.PlatformNameEn;
                var defaultCopyright = isArabic ? GeneralSettingsDefaults.CopyrightTextAr : GeneralSettingsDefaults.CopyrightTextEn;
                return new EmailBrandingContext(
                    defaultName,
                    WebUtility.HtmlEncode(defaultName),
                    null,
                    null,
                    null,
                    WebUtility.HtmlEncode(defaultCopyright));
            }

            var general = _platformSettingsService.GetGeneralSettingsAsync(CancellationToken.None).GetAwaiter().GetResult();
            var name = general.GetPlatformName(language);
            var copyright = general.GetCopyrightText(language);
            string? logoUrl = null;
            if (!string.IsNullOrWhiteSpace(general.LightLogoUrl))
            {
                var origin = _configuration?["Dashboard:Origin"]?.TrimEnd('/');
                logoUrl = !string.IsNullOrWhiteSpace(origin)
                    ? $"{origin}{general.LightLogoUrl}"
                    : general.LightLogoUrl;
            }

            return new EmailBrandingContext(
                name,
                WebUtility.HtmlEncode(name),
                logoUrl,
                general.SupportEmail,
                general.OfficialWebsite,
                WebUtility.HtmlEncode(copyright));
        }

        private static string BuildBrandMarkHtml(EmailBrandingContext brand, string align, string dir, string padSide)
        {
            if (!string.IsNullOrWhiteSpace(brand.AbsoluteLogoUrl))
            {
                return $@"<table role='presentation' dir='{dir}' border='0' cellspacing='0' cellpadding='0'>
                                    <tr>
                                        <td align='center' style='vertical-align:middle;'><img src='{WebUtility.HtmlEncode(brand.AbsoluteLogoUrl)}' alt='{brand.EncodedPlatformName}' style='height:40px;width:auto;max-width:140px;border-radius:8px;display:block;' /></td>
                                        <td align='{align}' dir='{dir}' style='padding-{padSide}:10px;font-size:18px;font-weight:700;color:#1d5358;'>{brand.EncodedPlatformName}</td>
                                    </tr>
                                </table>";
            }

            var isDefaultTaboor = string.Equals(brand.PlatformName, GeneralSettingsDefaults.PlatformNameEn, StringComparison.OrdinalIgnoreCase);
            var wordmark = isDefaultTaboor
                ? "taboor<span style='color:#efa253;'>.</span>"
                : $"{brand.EncodedPlatformName}<span style='color:#efa253;'>.</span>";
            var monogram = isDefaultTaboor
                ? "Tb"
                : WebUtility.HtmlEncode(brand.PlatformName.Length >= 2 ? brand.PlatformName[..2].ToUpperInvariant() : brand.PlatformName.ToUpperInvariant());

            return $@"<table role='presentation' dir='{dir}' border='0' cellspacing='0' cellpadding='0'>
                                    <tr>
                                        <td align='center' style='width:40px;height:40px;background-color:#1d5358;border-radius:10px;color:#ffffff;font-weight:700;font-size:16px;vertical-align:middle;'>{monogram}</td>
                                        <td align='{align}' dir='{dir}' style='padding-{padSide}:10px;font-size:18px;font-weight:700;color:#1d5358;'>{wordmark}</td>
                                    </tr>
                                </table>";
        }

        private static string BuildEmailFooterHtml(EmailBrandingContext brand, string dir, string privacy, string terms, string support)
        {
            var supportHref = !string.IsNullOrWhiteSpace(brand.SupportEmail)
                ? $"mailto:{WebUtility.HtmlEncode(brand.SupportEmail)}"
                : (!string.IsNullOrWhiteSpace(brand.OfficialWebsite) ? WebUtility.HtmlEncode(brand.OfficialWebsite) : "#");
            var supportText = !string.IsNullOrWhiteSpace(brand.SupportEmail)
                ? $"{support} ({WebUtility.HtmlEncode(brand.SupportEmail)})"
                : support;

            return $@"<td align='center' dir='{dir}' style='background-color:#f7f5ec;padding:16px 24px;border-top:1px solid #eef2f5;'>
                    <div dir='{dir}' style='margin-bottom:8px;'>
                        <a href='#' target='_blank' style='color:#6b7280;text-decoration:none;font-size:12px;'>{privacy}</a>
                        <span style='color:#d1d5db;padding:0 4px;'>&middot;</span>
                        <a href='#' target='_blank' style='color:#6b7280;text-decoration:none;font-size:12px;'>{terms}</a>
                        <span style='color:#d1d5db;padding:0 4px;'>&middot;</span>
                        <a href='{supportHref}' target='_blank' style='color:#6b7280;text-decoration:none;font-size:12px;'>{supportText}</a>
                    </div>
                    <div dir='{dir}' style='color:#9ca3af;font-size:11px;'>
                        {brand.EncodedCopyright}
                    </div>
                </td>";
        }

        private static string FormatSpokenDigits(string code) =>
            string.Join(" ", code.Trim().ToCharArray());

        private static string BuildPreheader(string text) =>
            $"<div style='display:none;font-size:1px;color:#f7f5ec;line-height:1px;max-height:0px;max-width:0px;opacity:0;overflow:hidden;'>{System.Net.WebUtility.HtmlEncode(text)}</div>";

        private static string BuildOtpCodeBlock(string code, string ariaPrefix)
        {
            var trimmed = code.Trim();
            var encodedCode = System.Net.WebUtility.HtmlEncode(trimmed);
            var ariaLabel = System.Net.WebUtility.HtmlEncode($"{ariaPrefix}: {FormatSpokenDigits(trimmed)}");
            return $"<p dir='ltr' aria-label='{ariaLabel}' style='font-size:28px;font-weight:700;color:#1d5358;letter-spacing:6px;text-align:center;margin:0 0 12px;padding:18px;background-color:#f7f5ec;border-radius:12px;border:2px dashed #efa253;font-family:ui-monospace,SFMono-Regular,Menlo,Monaco,Consolas,monospace;'><code style='font-family:inherit;font-size:inherit;color:inherit;background:transparent;'>{encodedCode}</code></p>";
        }

        /// <summary>
        /// Generates the email verification (OTP) HTML template.
        /// </summary>
        /// <param name="code">The OTP code.</param>
        /// <param name="language">The preferred language ("ar" or "en").</param>
        /// <returns>HTML content of the verification email.</returns>
        public string GenerateVerificationEmail(string code, string language)
        {
            var originalCulture = CultureInfo.CurrentUICulture;
            CultureInfo.CurrentUICulture = new CultureInfo(language);

            var dir = _localizer["EmailHtmlDir"].Value ?? (language.StartsWith("ar") ? "rtl" : "ltr");
            var isEn = !language.StartsWith("ar");
            var fontStack = dir == "rtl"
                ? "'Cairo', Tahoma, Arial, sans-serif"
                : "-apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif";
            var googleFontLink = dir == "rtl"
                ? "https://fonts.googleapis.com/css2?family=Cairo:wght@400;600;700&display=swap"
                : "https://fonts.googleapis.com/css2?family=Inter:wght@400;600;700&display=swap";
            var oppDir = dir == "rtl" ? "ltr" : "rtl";
            var align = isEn ? "left" : "right";
            var padSide = isEn ? "left" : "right";
            var brand = ResolveEmailBranding(language);

            var title = _localizer["EmailVerificationTitle"];
            var heading = _localizer["EmailVerificationTitle"];
            var message = _localizer["EmailVerificationMsg"];
            var codeValid = _localizer["EmailCodeValid10Min"];
            var securityWarning = _localizer["EmailSecurityWarning"];
            var securityWarningMsg = _localizer["EmailVerificationWarning"];
            var privacy = _localizer["EmailPrivacyPolicy"];
            var terms = _localizer["EmailTerms"];
            var support = _localizer["EmailSupport"];
            var allRights = _localizer["EmailAllRightsReserved"];

            var preheader = BuildPreheader(isEn
                ? $"Your Taboor verification code is {code.Trim()}. Valid for 10 minutes."
                : $"رمز التحقق الخاص بك في طابور هو {code.Trim()}. صالح لمدة 10 دقائق.");
            var ariaPrefix = isEn ? "Verification code" : "رمز التحقق";
            var codeBlock = BuildOtpCodeBlock(code, ariaPrefix);

            var result = $@"
<!DOCTYPE html>
<html lang='{(isEn ? "en" : "ar")}' dir='{dir}' xmlns='http://www.w3.org/1999/xhtml'>
<head>
    <meta charset='UTF-8'>
    <meta name='viewport' content='width=device-width, initial-scale=1.0'>
    <meta http-equiv='X-UA-Compatible' content='IE=edge'>
    <title>{brand.EncodedPlatformName} - {title}</title>
    <link href='{googleFontLink}' rel='stylesheet'>
    <style type='text/css'>
        body, table, td, a {{ font-family: {fontStack} !important; }}
        @@media only screen and (max-width:600px) {{
            .email-container {{ width:100% !important; max-width:100% !important; }}
            .resp-pad {{ padding-left:16px !important; padding-right:16px !important; }}
            .btn-stack {{ display:block !important; width:100% !important; box-sizing:border-box !important; }}
        }}
    </style>
</head>
<body style='margin:0;padding:0;background-color:#f7f5ec;font-family:{fontStack};direction:{dir};-webkit-text-size-adjust:100%;-ms-text-size-adjust:100%;'>
{preheader}
<table role='presentation' dir='{dir}' width='100%' border='0' cellspacing='0' cellpadding='0' style='background-color:#f7f5ec;table-layout:fixed;'>
<tr>
    <td align='center' style='padding:20px 10px;' class='resp-pad'>

        <table role='presentation' dir='{dir}' width='100%' border='0' cellspacing='0' cellpadding='0' class='email-container' style='max-width:560px;margin:0 auto;background-color:#ffffff;border-radius:16px;overflow:hidden;border-collapse:separate;box-shadow:0 10px 30px rgba(0,0,0,0.05);'>

            <!-- Header -->
            <tr>
                <td dir='{dir}' align='{align}' style='padding:28px 32px 20px;border-bottom:1px solid #eef2f5;' class='resp-pad'>
                    <table role='presentation' dir='{dir}' width='100%' border='0' cellspacing='0' cellpadding='0'>
                        <tr>
                            <td align='{align}' dir='{dir}' style='vertical-align:middle;'>
                                {BuildBrandMarkHtml(brand, align, dir, padSide)}
                            </td>
                            <td align='{oppDir}' dir='{oppDir}' style='vertical-align:middle;'>
                                <span style='background-color:#efa253;color:#103f4b;font-size:11px;font-weight:700;padding:4px 12px;border-radius:20px;border:1px solid #efa253;display:inline-block;'>{title}</span>
                            </td>
                        </tr>
                    </table>
                </td>
            </tr>

            <!-- Body -->
            <tr>
                <td dir='{dir}' align='{align}' style='padding:28px 32px;' class='resp-pad'>

                    <h1 dir='{dir}' style='font-size:20px;font-weight:700;color:#1d5358;margin:0 0 8px;text-align:{align};'>
                        {heading}
                    </h1>

                    <p dir='{dir}' style='color:#6b7280;font-size:14px;line-height:1.6;margin:0 0 24px;padding-bottom:16px;border-bottom:2px dashed #eef2f5;text-align:{align};'>
                        {message}
                    </p>

                    <!-- Verification Code -->
                    {codeBlock}

                    <p dir='{dir}' style='font-size:12px;color:#9ca3af;text-align:center;margin:0 0 24px;'>
                        {codeValid}
                    </p>

                    <!-- Security Warning -->
                    <table role='presentation' dir='{dir}' width='100%' border='0' cellspacing='0' cellpadding='0' style='background-color:#fdf6f0;border-radius:10px;margin-bottom:24px;border-{padSide}:4px solid #efa253;'>
                        <tr>
                            <td align='{align}' dir='{dir}' style='padding:14px 16px;font-size:13px;color:#7a4a12;line-height:1.5;'>
                                <strong style='display:block;font-size:14px;font-weight:700;margin-bottom:2px;color:#6b3d0a;'>{securityWarning}</strong>
                                {securityWarningMsg}
                            </td>
                        </tr>
                    </table>

                </td>
            </tr>

            <!-- Footer -->
            <tr>
                {BuildEmailFooterHtml(brand, dir, privacy, terms, support)}
            </tr>

        </table>

    </td>
</tr>
</table>
</body>
</html>";

            CultureInfo.CurrentUICulture = originalCulture;
            return result;
        }

        /// <summary>
        /// Generates the password reset (OTP) HTML template.
        /// </summary>
        /// <param name="code">The reset code.</param>
        /// <param name="language">The preferred language ("ar" or "en").</param>
        /// <returns>HTML content of the password reset email.</returns>
        public string GeneratePasswordResetEmail(string code, string language)
        {
            var originalCulture = CultureInfo.CurrentUICulture;
            CultureInfo.CurrentUICulture = new CultureInfo(language);

            var dir = _localizer["EmailHtmlDir"].Value ?? (language.StartsWith("ar") ? "rtl" : "ltr");
            var isEn = !language.StartsWith("ar");
            var fontStack = dir == "rtl"
                ? "'Cairo', Tahoma, Arial, sans-serif"
                : "-apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif";
            var googleFontLink = dir == "rtl"
                ? "https://fonts.googleapis.com/css2?family=Cairo:wght@400;600;700&display=swap"
                : "https://fonts.googleapis.com/css2?family=Inter:wght@400;600;700&display=swap";
            var oppDir = dir == "rtl" ? "ltr" : "rtl";
            var align = isEn ? "left" : "right";
            var padSide = isEn ? "left" : "right";
            var brand = ResolveEmailBranding(language);

            var title = _localizer["EmailPwdResetTitle"];
            var message = _localizer["EmailPwdResetMsg"];
            var codeValid = _localizer["EmailCodeValid10Min"];
            var securityNote = _localizer["EmailSecurityNote"];
            var securityWarning = _localizer["EmailSecurityWarning"];
            var warningMsg = _localizer["EmailPwdResetWarning"];
            var neverAskCode = _localizer["EmailNeverAskCode"];
            var privacy = _localizer["EmailPrivacyPolicy"];
            var terms = _localizer["EmailTerms"];
            var support = _localizer["EmailSupport"];
            var allRights = _localizer["EmailAllRightsReserved"];

            var preheader = BuildPreheader(isEn
                ? $"Your Taboor password reset code is {code.Trim()}. Valid for 10 minutes."
                : $"رمز إعادة تعيين كلمة المرور في طابور هو {code.Trim()}. صالح لمدة 10 دقائق.");
            var ariaPrefix = isEn ? "Password reset code" : "رمز إعادة تعيين كلمة المرور";
            var codeBlock = BuildOtpCodeBlock(code, ariaPrefix);

            var result = $@"
<!DOCTYPE html>
<html lang='{(isEn ? "en" : "ar")}' dir='{dir}' xmlns='http://www.w3.org/1999/xhtml'>
<head>
    <meta charset='UTF-8'>
    <meta name='viewport' content='width=device-width, initial-scale=1.0'>
    <meta http-equiv='X-UA-Compatible' content='IE=edge'>
    <title>{brand.EncodedPlatformName} - {title}</title>
    <link href='{googleFontLink}' rel='stylesheet'>
    <style type='text/css'>
        body, table, td, a {{ font-family: {fontStack} !important; }}
        @@media only screen and (max-width:600px) {{
            .email-container {{ width:100% !important; max-width:100% !important; }}
            .resp-pad {{ padding-left:16px !important; padding-right:16px !important; }}
            .btn-stack {{ display:block !important; width:100% !important; box-sizing:border-box !important; }}
        }}
    </style>
</head>
<body style='margin:0;padding:0;background-color:#f7f5ec;font-family:{fontStack};direction:{dir};-webkit-text-size-adjust:100%;-ms-text-size-adjust:100%;'>
{preheader}
<table role='presentation' dir='{dir}' width='100%' border='0' cellspacing='0' cellpadding='0' style='background-color:#f7f5ec;table-layout:fixed;'>
<tr>
    <td align='center' style='padding:20px 10px;' class='resp-pad'>

        <table role='presentation' dir='{dir}' width='100%' border='0' cellspacing='0' cellpadding='0' class='email-container' style='max-width:560px;margin:0 auto;background-color:#ffffff;border-radius:16px;overflow:hidden;border-collapse:separate;box-shadow:0 10px 30px rgba(0,0,0,0.05);'>

            <!-- Header -->
            <tr>
                <td dir='{dir}' align='{align}' style='padding:28px 32px 20px;border-bottom:1px solid #eef2f5;' class='resp-pad'>
                    <table role='presentation' dir='{dir}' width='100%' border='0' cellspacing='0' cellpadding='0'>
                        <tr>
                            <td align='{align}' dir='{dir}' style='vertical-align:middle;'>
                                {BuildBrandMarkHtml(brand, align, dir, padSide)}
                            </td>
                            <td align='{oppDir}' dir='{oppDir}' style='vertical-align:middle;'>
                                <span style='background-color:#efa253;color:#103f4b;font-size:11px;font-weight:700;padding:4px 12px;border-radius:20px;border:1px solid #efa253;display:inline-block;'>{title}</span>
                            </td>
                        </tr>
                    </table>
                </td>
            </tr>

            <!-- Body -->
            <tr>
                <td dir='{dir}' align='{align}' style='padding:28px 32px;' class='resp-pad'>

                    <h1 dir='{dir}' style='font-size:20px;font-weight:700;color:#1d5358;margin:0 0 8px;text-align:{align};'>
                        {title}
                    </h1>

                    <p dir='{dir}' style='color:#6b7280;font-size:14px;line-height:1.6;margin:0 0 24px;padding-bottom:16px;border-bottom:2px dashed #eef2f5;text-align:{align};'>
                        {message}
                    </p>

                    <!-- Reset Code -->
                    {codeBlock}

                    <p dir='{dir}' style='font-size:12px;color:#9ca3af;text-align:center;margin:0 0 16px;'>
                        {codeValid}
                    </p>

                    <div dir='{dir}' style='font-size:12px;color:#9ca3af;text-align:center;margin-bottom:24px;'>
                        {securityNote}
                    </div>

                    <!-- Security Warning -->
                    <table role='presentation' dir='{dir}' width='100%' border='0' cellspacing='0' cellpadding='0' style='background-color:#fdf6f0;border-radius:10px;margin-bottom:12px;border-{padSide}:4px solid #efa253;'>
                        <tr>
                            <td align='{align}' dir='{dir}' style='padding:14px 16px;font-size:13px;color:#7a4a12;line-height:1.5;'>
                                <strong style='display:block;font-size:14px;font-weight:700;margin-bottom:2px;color:#6b3d0a;'>{securityWarning}</strong>
                                {warningMsg}
                            </td>
                        </tr>
                    </table>

                    <div dir='{dir}' style='font-size:12px;color:#9ca3af;text-align:center;'>
                        {neverAskCode}
                    </div>

                </td>
            </tr>

            <!-- Footer -->
            <tr>
                {BuildEmailFooterHtml(brand, dir, privacy, terms, support)}
            </tr>

        </table>

    </td>
</tr>
</table>
</body>
</html>";

            CultureInfo.CurrentUICulture = originalCulture;
            return result;
        }

        /// <summary>
        /// Generates the password changed confirmation HTML template.
        /// </summary>
        /// <param name="language">The preferred language ("ar" or "en").</param>
        /// <returns>HTML content of the confirmation email.</returns>
        public string GeneratePasswordResetConfirmationEmail(string language)
        {
            var originalCulture = CultureInfo.CurrentUICulture;
            CultureInfo.CurrentUICulture = new CultureInfo(language);

            var dir = _localizer["EmailHtmlDir"].Value ?? (language.StartsWith("ar") ? "rtl" : "ltr");
            var isEn = !language.StartsWith("ar");
            var fontStack = dir == "rtl"
                ? "'Cairo', Tahoma, Arial, sans-serif"
                : "-apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif";
            var googleFontLink = dir == "rtl"
                ? "https://fonts.googleapis.com/css2?family=Cairo:wght@400;600;700&display=swap"
                : "https://fonts.googleapis.com/css2?family=Inter:wght@400;600;700&display=swap";
            var align = isEn ? "left" : "right";
            var padSide = isEn ? "left" : "right";
            var brand = ResolveEmailBranding(language);

            var title = _localizer["EmailPwdChangedSuccessTitle"];
            var congratulations = _localizer["EmailCongratulations"];
            var successMsg = _localizer["EmailPwdChangedSuccessMsg"];
            var canLoginNow = _localizer["EmailCanLoginNow"];
            var privacy = _localizer["EmailPrivacyPolicy"];
            var terms = _localizer["EmailTerms"];
            var support = _localizer["EmailSupport"];
            var allRights = _localizer["EmailAllRightsReserved"];

            var result = $@"
<!DOCTYPE html>
<html lang='{(isEn ? "en" : "ar")}' dir='{dir}' xmlns='http://www.w3.org/1999/xhtml'>
<head>
    <meta charset='UTF-8'>
    <meta name='viewport' content='width=device-width, initial-scale=1.0'>
    <meta http-equiv='X-UA-Compatible' content='IE=edge'>
    <title>{brand.EncodedPlatformName} - {title}</title>
    <link href='{googleFontLink}' rel='stylesheet'>
    <style type='text/css'>
        body, table, td, a {{ font-family: {fontStack} !important; }}
        @@media only screen and (max-width:600px) {{
            .email-container {{ width:100% !important; max-width:100% !important; }}
            .resp-pad {{ padding-left:16px !important; padding-right:16px !important; }}
            .btn-stack {{ display:block !important; width:100% !important; box-sizing:border-box !important; }}
        }}
    </style>
</head>
<body style='margin:0;padding:0;background-color:#f7f5ec;font-family:{fontStack};direction:{dir};-webkit-text-size-adjust:100%;-ms-text-size-adjust:100%;'>
<table role='presentation' dir='{dir}' width='100%' border='0' cellspacing='0' cellpadding='0' style='background-color:#f7f5ec;table-layout:fixed;'>
<tr>
    <td align='center' style='padding:20px 10px;' class='resp-pad'>

        <table role='presentation' dir='{dir}' width='100%' border='0' cellspacing='0' cellpadding='0' class='email-container' style='max-width:560px;margin:0 auto;background-color:#ffffff;border-radius:16px;overflow:hidden;border-collapse:separate;box-shadow:0 10px 30px rgba(0,0,0,0.05);'>

            <!-- Header -->
            <tr>
                <td dir='{dir}' align='{align}' style='padding:28px 32px 20px;border-bottom:1px solid #eef2f5;' class='resp-pad'>
                    <table role='presentation' dir='{dir}' width='100%' border='0' cellspacing='0' cellpadding='0'>
                        <tr>
                            <td align='{align}' dir='{dir}' style='vertical-align:middle;'>
                                {BuildBrandMarkHtml(brand, align, dir, padSide)}
                            </td>
                            <td align='{(dir == "rtl" ? "left" : "right")}' dir='{(dir == "rtl" ? "ltr" : "rtl")}' style='vertical-align:middle;'>
                                <span style='background-color:#e3f3ee;color:#1d5358;font-size:11px;font-weight:700;padding:4px 12px;border-radius:20px;border:1px solid #159f99;display:inline-block;'>{title}</span>
                            </td>
                        </tr>
                    </table>
                </td>
            </tr>

            <!-- Body -->
            <tr>
                <td dir='{dir}' align='{align}' style='padding:28px 32px;' class='resp-pad'>

                    <div dir='{dir}' style='font-size:20px;font-weight:700;color:#1d5358;margin-bottom:8px;text-align:{align};'>
                        {congratulations}
                    </div>

                    <div dir='{dir}' style='color:#6b7280;font-size:14px;line-height:1.6;margin-bottom:16px;padding-bottom:16px;border-bottom:2px dashed #eef2f5;text-align:{align};'>
                        {successMsg}
                    </div>

                    <!-- Success Check -->
                    <table role='presentation' dir='{dir}' width='100%' border='0' cellspacing='0' cellpadding='0' style='background-color:#e3f3ee;border-radius:10px;margin-bottom:16px;border-{padSide}:4px solid #159f99;'>
                        <tr>
                            <td align='center' dir='{dir}' style='padding:18px 16px;'>
                                <div style='width:48px;height:48px;background-color:#159f99;border-radius:50%;color:#ffffff;font-size:24px;font-weight:700;line-height:48px;text-align:center;margin:0 auto 8px auto;'>&#10003;</div>
                                <div style='font-size:14px;font-weight:700;color:#103f4b;'>{canLoginNow}</div>
                            </td>
                        </tr>
                    </table>

                </td>
            </tr>

            <!-- Footer -->
            <tr>
                {BuildEmailFooterHtml(brand, dir, privacy, terms, support)}
            </tr>

        </table>

    </td>
</tr>
</table>
</body>
</html>";

            CultureInfo.CurrentUICulture = originalCulture;
            return result;
        }

        /// <inheritdoc />
        public string GenerateTenantOwnerWelcomeEmail(string tenantName, string ownerName, string? setupCode, string language, string? setupUrl = null)
        {
            var isEn = !language.StartsWith("ar", StringComparison.OrdinalIgnoreCase);
            var dir = isEn ? "ltr" : "rtl";
            var oppDir = dir == "rtl" ? "ltr" : "rtl";
            var align = isEn ? "left" : "right";
            var padSide = isEn ? "left" : "right";
            var fontStack = dir == "rtl"
                ? "'Cairo', Tahoma, Arial, sans-serif"
                : "-apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif";
            var googleFontLink = dir == "rtl"
                ? "https://fonts.googleapis.com/css2?family=Cairo:wght@400;600;700&display=swap"
                : "https://fonts.googleapis.com/css2?family=Inter:wght@400;600;700&display=swap";

            var encodedTenant = System.Net.WebUtility.HtmlEncode(tenantName);
            var encodedOwner = System.Net.WebUtility.HtmlEncode(ownerName);
            var brand = ResolveEmailBranding(language);

            var badgeTitle = isEn ? $"Welcome to {brand.EncodedPlatformName}" : $"مرحباً بك في {brand.EncodedPlatformName}";
            var heading = isEn ? $"Welcome, {encodedOwner}!" : $"أهلاً بك يا {encodedOwner}!";
            var bodyMsg = isEn
                ? $"Your business organization <strong>{encodedTenant}</strong> has been registered on <strong>Taboor</strong> and assigned to your account as Owner."
                : $"تم تسجيل منشأة <strong>{encodedTenant}</strong> على منصة <strong>طابور</strong> وربطها بحسابك كمالك للمنشأة.";

            var ctaBlock = string.IsNullOrWhiteSpace(setupUrl)
                ? string.Empty
                : $@"
                    <div style='text-align:center;margin-top:16px;'>
                        <a href='{System.Net.WebUtility.HtmlEncode(setupUrl)}' target='_blank' style='background-color:#1d5358;color:#ffffff;text-decoration:none;padding:12px 28px;border-radius:10px;font-size:14px;font-weight:700;display:inline-block;'>
                            {(isEn ? "Set Your Password" : "تعيين كلمة المرور")}
                        </a>
                    </div>";

            var preheader = string.IsNullOrWhiteSpace(setupCode)
                ? string.Empty
                : BuildPreheader(isEn
                    ? $"Your Taboor verification code is {setupCode.Trim()}. Valid for 24 hours."
                    : $"كود التفعيل الخاص بك في طابور هو {setupCode.Trim()}. صالح لمدة 24 ساعة.");

            var setupSection = string.IsNullOrWhiteSpace(setupCode)
                ? $@"
                    <p dir='{dir}' style='margin:0;padding:16px;background-color:#e3f3ee;border-radius:10px;border-{padSide}:4px solid #159f99;color:#103f4b;font-size:13px;line-height:1.6;text-align:{align};'>
                        {(isEn
                            ? "You can sign in immediately using your existing Taboor account credentials to start managing branches, services, and queues."
                            : "يمكنك تسجيل الدخول مباشرةً باستخدام بيانات حسابك الحالية في طابور لبدء إدارة الفروع والخدمات والطوابير.")}
                    </p>"
                : $@"
                    <p dir='{dir}' style='color:#4b5563;font-size:13px;line-height:1.6;margin:0 0 14px;text-align:{align};'>
                        {(isEn
                            ? "Here is your Taboor account verification code. Click the button below (or open <strong>Set Password</strong> on the login screen) and enter this code:"
                            : "إليك كود تفعيل حسابك في طابور. اضغط على الزر أدناه (أو افتح خيار <strong>تعيين كلمة المرور</strong> في شاشة تسجيل الدخول) وأدخل هذا الكود:")}
                    </p>
                    {BuildOtpCodeBlock(setupCode, isEn ? "Account setup code" : "كود تفعيل الحساب")}
                    <p dir='{dir}' style='font-size:12px;color:#6b7280;text-align:center;margin:0 0 8px;'>
                        {(isEn
                            ? "This code is valid for <strong>24 hours</strong> and can only be used once."
                            : "هذا الكود صالح لمدة <strong>24 ساعة</strong> ويُستخدم مرة واحدة فقط.")}
                    </p>
                    <p dir='{dir}' style='font-size:12px;color:#9ca3af;text-align:center;margin:0 0 16px;'>
                        {(isEn
                            ? "Please don't share this code with anyone."
                            : "يرجى عدم مشاركة هذا الكود مع أي شخص.")}
                    </p>
                    {ctaBlock}";

            var rights = isEn ? "All rights reserved." : "جميع الحقوق محفوظة.";

            return $@"
<!DOCTYPE html>
<html lang='{(isEn ? "en" : "ar")}' dir='{dir}' xmlns='http://www.w3.org/1999/xhtml'>
<head>
    <meta charset='UTF-8'>
    <meta name='viewport' content='width=device-width, initial-scale=1.0'>
    <title>Taboor - {badgeTitle}</title>
    <link href='{googleFontLink}' rel='stylesheet'>
    <style type='text/css'>
        body, table, td, a {{ font-family: {fontStack} !important; }}
    </style>
</head>
<body style='margin:0;padding:0;background-color:#f7f5ec;font-family:{fontStack};direction:{dir};'>
{preheader}
<table role='presentation' dir='{dir}' width='100%' border='0' cellspacing='0' cellpadding='0' style='background-color:#f7f5ec;table-layout:fixed;'>
<tr>
    <td align='center' style='padding:20px 10px;'>
        <table role='presentation' dir='{dir}' width='100%' border='0' cellspacing='0' cellpadding='0' style='max-width:560px;margin:0 auto;background-color:#ffffff;border-radius:16px;overflow:hidden;border-collapse:separate;box-shadow:0 10px 30px rgba(0,0,0,0.05);'>
            <tr>
                <td dir='{dir}' align='{align}' style='padding:28px 32px 20px;border-bottom:1px solid #eef2f5;'>
                    <table role='presentation' dir='{dir}' width='100%' border='0' cellspacing='0' cellpadding='0'>
                        <tr>
                            <td align='{align}' dir='{dir}' style='vertical-align:middle;'>
                                {BuildBrandMarkHtml(brand, align, dir, padSide)}
                            </td>
                            <td align='{oppDir}' dir='{oppDir}' style='vertical-align:middle;'>
                                <span style='background-color:#efa253;color:#103f4b;font-size:11px;font-weight:700;padding:4px 12px;border-radius:20px;display:inline-block;'>{badgeTitle}</span>
                            </td>
                        </tr>
                    </table>
                </td>
            </tr>
            <tr>
                <td dir='{dir}' align='{align}' style='padding:28px 32px;'>
                    <h1 dir='{dir}' style='font-size:20px;font-weight:700;color:#1d5358;margin:0 0 8px;text-align:{align};'>{heading}</h1>
                    <p dir='{dir}' style='color:#6b7280;font-size:14px;line-height:1.6;margin:0 0 20px;padding-bottom:16px;border-bottom:2px dashed #eef2f5;text-align:{align};'>{bodyMsg}</p>
                    {setupSection}
                </td>
            </tr>
            <tr>
                <td align='center' dir='{dir}' style='background-color:#f7f5ec;padding:16px 24px;border-top:1px solid #eef2f5;'>
                    <div dir='{dir}' style='color:#9ca3af;font-size:11px;'>&copy; {DateTime.Now.Year} taboor<span style='color:#efa253;'>.</span> &middot; {rights}</div>
                </td>
            </tr>
        </table>
    </td>
</tr>
</table>
</body>
</html>";
        }

        public string GenerateUserInvitationEmail(string fullName, string inviteUrl, int expiryHours, string language)
        {
            var isAr = language.StartsWith("ar", StringComparison.OrdinalIgnoreCase);
            var dir = isAr ? "rtl" : "ltr";
            var align = isAr ? "right" : "left";
            var brand = ResolveEmailBranding(language);
            var encodedName = System.Net.WebUtility.HtmlEncode(fullName);
            var encodedUrl = System.Net.WebUtility.HtmlEncode(inviteUrl);
            var title = isAr ? $"دعوة لتفعيل حسابك في {brand.EncodedPlatformName}" : $"You're Invited to {brand.EncodedPlatformName}";
            var body = isAr
                ? $"مرحباً {encodedName}، تم إنشاء حساب لك على منصة {brand.EncodedPlatformName}. اضغط على الزر أدناه لتعيين كلمة المرور وتفعيل حسابك. تنتهي صلاحية هذه الدعوة خلال {expiryHours} ساعة."
                : $"Hello {encodedName}, an account has been created for you on {brand.EncodedPlatformName}. Click the button below to set your password and activate your account. This invitation expires in {expiryHours} hours.";
            var cta = isAr ? "تفعيل الحساب وتعيين كلمة المرور" : "Activate Account & Set Password";

            return BuildActionEmailHtml(brand, dir, align, title, body, cta, encodedUrl);
        }

        public string GenerateEmailChangeVerificationEmail(string fullName, string verifyUrl, string newEmail, int expiryHours, string language)
        {
            var isAr = language.StartsWith("ar", StringComparison.OrdinalIgnoreCase);
            var dir = isAr ? "rtl" : "ltr";
            var align = isAr ? "right" : "left";
            var brand = ResolveEmailBranding(language);
            var encodedName = System.Net.WebUtility.HtmlEncode(fullName);
            var encodedEmail = System.Net.WebUtility.HtmlEncode(newEmail);
            var encodedUrl = System.Net.WebUtility.HtmlEncode(verifyUrl);
            var title = isAr ? "تأكيد تغيير البريد الإلكتروني" : "Confirm Your New Email Address";
            var body = isAr
                ? $"مرحباً {encodedName}، تم طلب تغيير البريد الإلكتروني لحسابك على {brand.EncodedPlatformName} إلى {encodedEmail}. اضغط على الزر أدناه لتأكيد هذا التغيير خلال {expiryHours} ساعة."
                : $"Hello {encodedName}, a request was made to change your {brand.EncodedPlatformName} account email to {encodedEmail}. Click the button below to confirm within {expiryHours} hours.";
            var cta = isAr ? "تأكيد البريد الإلكتروني الجديد" : "Confirm New Email";

            return BuildActionEmailHtml(brand, dir, align, title, body, cta, encodedUrl);
        }

        public string GenerateEmailChangeNotificationEmail(string fullName, string newEmail, string language)
        {
            var isAr = language.StartsWith("ar", StringComparison.OrdinalIgnoreCase);
            var dir = isAr ? "rtl" : "ltr";
            var align = isAr ? "right" : "left";
            var brand = ResolveEmailBranding(language);
            var encodedName = System.Net.WebUtility.HtmlEncode(fullName);
            var encodedEmail = System.Net.WebUtility.HtmlEncode(newEmail);
            var title = isAr ? "تنبيه أمني: طلب تغيير البريد الإلكتروني" : "Security Notice: Email Change Requested";
            var body = isAr
                ? $"مرحباً {encodedName}، تم تقديم طلب لتغيير البريد الإلكتروني المرتبط بحسابك على {brand.EncodedPlatformName} إلى {encodedEmail}. إذا لم تتعرف على هذا الطلب، يرجى التواصل مع الدعم فوراً."
                : $"Hello {encodedName}, a request was initiated to change your {brand.EncodedPlatformName} account email to {encodedEmail}. If you did not authorize this, contact support immediately.";

            return BuildActionEmailHtml(brand, dir, align, title, body, null, null);
        }

        private static string BuildActionEmailHtml(EmailBrandingContext brand, string dir, string align, string title, string body, string? ctaText, string? ctaUrl)
        {
            var buttonHtml = !string.IsNullOrWhiteSpace(ctaText) && !string.IsNullOrWhiteSpace(ctaUrl)
                ? $"<div style='margin:24px 0;text-align:center;'><a href='{ctaUrl}' style='display:inline-block;background-color:#1d5358;color:#ffffff;text-decoration:none;font-weight:600;font-size:14px;padding:12px 24px;border-radius:10px;'>{ctaText}</a></div>"
                : string.Empty;
            var headerBrand = string.Equals(brand.PlatformName, GeneralSettingsDefaults.PlatformNameEn, StringComparison.OrdinalIgnoreCase)
                ? "taboor<span style='color:#efa253;'>.</span>"
                : $"{brand.EncodedPlatformName}<span style='color:#efa253;'>.</span>";

            return $@"<!DOCTYPE html>
<html dir='{dir}'>
<body style='margin:0;padding:24px;background-color:#f7f5ec;font-family:-apple-system,BlinkMacSystemFont,Segoe UI,Roboto,Arial,sans-serif;'>
<table role='presentation' width='100%' border='0' cellspacing='0' cellpadding='0'>
<tr><td align='center'>
<table role='presentation' width='560' border='0' cellspacing='0' cellpadding='0' style='max-width:560px;background-color:#ffffff;border-radius:14px;border:1px solid #e5e7eb;overflow:hidden;'>
<tr><td style='padding:24px 32px;background-color:#1d5358;color:#ffffff;font-size:20px;font-weight:700;'>{headerBrand}</td></tr>
<tr><td dir='{dir}' align='{align}' style='padding:28px 32px;'>
<h1 dir='{dir}' style='margin:0 0 12px;font-size:20px;color:#1d5358;'>{title}</h1>
<p dir='{dir}' style='margin:0 0 16px;font-size:14px;line-height:1.6;color:#4b5563;'>{body}</p>
{buttonHtml}
</td></tr>
<tr><td align='center' dir='{dir}' style='background-color:#f7f5ec;padding:14px 24px;border-top:1px solid #eef2f5;color:#9ca3af;font-size:11px;'>{brand.EncodedCopyright}</td></tr>
</table>
</td></tr>
</table>
</body>
</html>";
        }
    }
}