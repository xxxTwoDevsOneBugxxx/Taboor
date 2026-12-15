using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Ganss.Xss;
using Microsoft.Extensions.Localization;
using Taboor_Application.Resources;

namespace Taboor_Application.Features.Settings.Email;

public interface IEmailTemplateEngine
{
    EmailTemplateValidationResultDto ValidateVariant(
        EmailTemplateDefinition definition,
        string language,
        string? subject,
        string? html,
        bool requireComplete);

    EmailTemplateValidationResultDto ValidateDraft(
        EmailTemplateDefinition definition,
        string? subjectEn,
        string? htmlEn,
        string? subjectAr,
        string? htmlAr,
        bool requireBothComplete);

    string RenderSubject(
        EmailTemplateDefinition definition,
        string subjectTemplate,
        IReadOnlyDictionary<string, string?> variables);

    string RenderHtml(
        EmailTemplateDefinition definition,
        string htmlTemplate,
        IReadOnlyDictionary<string, string?> variables);

    string ConvertHtmlToPlainText(string renderedHtml);
}

public sealed partial class EmailTemplateEngine(
    IStringLocalizer<SettingsResources> localizer) : IEmailTemplateEngine
{
    private const int MaxHtmlLengthBytes = 256 * 1024;
    private static readonly HtmlParser Parser = new();

    [GeneratedRegex(@"\{\{\s*([A-Za-z_][A-Za-z0-9_]*)\s*\}\}", RegexOptions.Compiled)]
    private static partial Regex ValidPlaceholderRegex();

    [GeneratedRegex(@"\{\{[^}]*\}\}", RegexOptions.Compiled)]
    private static partial Regex AnyBracePairRegex();

    [GeneratedRegex(@"<!--[\s\S]*?-->", RegexOptions.Compiled)]
    private static partial Regex HtmlCommentRegex();

    private static readonly HashSet<string> DangerousTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "iframe", "object", "embed", "form", "input", "textarea", "select", "button", "applet", "base"
    };

    public EmailTemplateValidationResultDto ValidateDraft(
        EmailTemplateDefinition definition,
        string? subjectEn,
        string? htmlEn,
        string? subjectAr,
        string? htmlAr,
        bool requireBothComplete)
    {
        var errors = new List<EmailValidationIssueDto>();
        var warnings = new List<EmailValidationIssueDto>();

        var enStarted = !string.IsNullOrWhiteSpace(subjectEn) || !string.IsNullOrWhiteSpace(htmlEn);
        var arStarted = !string.IsNullOrWhiteSpace(subjectAr) || !string.IsNullOrWhiteSpace(htmlAr);

        if (requireBothComplete || enStarted)
        {
            var enRes = ValidateVariant(definition, "en", subjectEn, htmlEn, requireComplete: true);
            errors.AddRange(enRes.Errors);
            warnings.AddRange(enRes.Warnings);
        }

        if (requireBothComplete || arStarted)
        {
            var arRes = ValidateVariant(definition, "ar", subjectAr, htmlAr, requireComplete: true);
            errors.AddRange(arRes.Errors);
            warnings.AddRange(arRes.Warnings);
        }

        return new EmailTemplateValidationResultDto(errors.Count == 0, errors, warnings);
    }

    public EmailTemplateValidationResultDto ValidateVariant(
        EmailTemplateDefinition definition,
        string language,
        string? subject,
        string? html,
        bool requireComplete)
    {
        var errors = new List<EmailValidationIssueDto>();
        var warnings = new List<EmailValidationIssueDto>();

        var normalizedSubject = subject ?? string.Empty;
        var normalizedHtml = html ?? string.Empty;

        if (requireComplete && string.IsNullOrWhiteSpace(normalizedSubject))
        {
            errors.Add(new(
                EmailValidationSeverity.Error,
                "Email.Validation.SubjectRequired",
                localizer["Email.Validation.SubjectRequired"],
                language,
                "subject"));
        }

        if (normalizedSubject.Contains('\r') || normalizedSubject.Contains('\n'))
        {
            errors.Add(new(
                EmailValidationSeverity.Error,
                "Email.Validation.SubjectCrlf",
                localizer["Email.Validation.SubjectCrlf"],
                language,
                "subject"));
        }

        if (normalizedSubject.Length > 200)
        {
            errors.Add(new(
                EmailValidationSeverity.Error,
                "Email.Validation.SubjectTooLong",
                localizer["Email.Validation.SubjectTooLong"],
                language,
                "subject"));
        }
        else if (normalizedSubject.Length > 78)
        {
            warnings.Add(new(
                EmailValidationSeverity.Warning,
                "Email.Warning.LongSubject",
                localizer["Email.Warning.LongSubject"],
                language,
                "subject"));
        }

        if (requireComplete && string.IsNullOrWhiteSpace(normalizedHtml))
        {
            errors.Add(new(
                EmailValidationSeverity.Error,
                "Email.Validation.HtmlRequired",
                localizer["Email.Validation.HtmlRequired"],
                language,
                "html"));
            return new EmailTemplateValidationResultDto(false, errors, warnings);
        }

        if (Encoding.UTF8.GetByteCount(normalizedHtml) > MaxHtmlLengthBytes)
        {
            errors.Add(new(
                EmailValidationSeverity.Error,
                "Email.Validation.TemplateTooLarge",
                localizer["Email.Validation.TemplateTooLarge"],
                language,
                "html"));
        }

        // Validate placeholders in both subject and HTML
        ValidatePlaceholders(definition, language, "subject", normalizedSubject, errors);
        ValidatePlaceholders(definition, language, "html", normalizedHtml, errors);

        if (string.IsNullOrWhiteSpace(normalizedHtml))
        {
            return new EmailTemplateValidationResultDto(errors.Count == 0, errors, warnings);
        }

        // Parse DOM with AngleSharp for authoritative security & semantic validation
        var doc = Parser.ParseDocument(normalizedHtml);

        InspectDangerousDom(doc, language, normalizedHtml, errors, warnings);

        // Required variable semantic checks (must not be only in comments or hidden elements)
        if (requireComplete)
        {
            var htmlWithoutComments = HtmlCommentRegex().Replace(normalizedHtml, string.Empty);
            foreach (var variable in definition.Variables.Where(v => v.Required))
            {
                var tokenRegex = new Regex($@"\{{\{{\s*{Regex.Escape(variable.Name)}\s*\}}\}}", RegexOptions.CultureInvariant);
                var inSubject = tokenRegex.IsMatch(normalizedSubject);
                var inUncommentedHtml = tokenRegex.IsMatch(htmlWithoutComments);

                if (!inSubject && !inUncommentedHtml)
                {
                    errors.Add(new(
                        EmailValidationSeverity.Error,
                        "Email.Validation.MissingRequiredVariable",
                        localizer["Email.Validation.MissingRequiredVariable", variable.Name],
                        language,
                        "html",
                        SuggestedFix: $"{{{{{variable.Name}}}}}"));
                    continue;
                }

                // If URL variable is required, verify it appears in a visible <a href="...">
                if (variable.Type is EmailVariableType.SensitiveUrl or EmailVariableType.TrustedUrl)
                {
                    var hasVisibleAnchor = doc.QuerySelectorAll("a[href]").Any(anchor =>
                        !IsHiddenElement(anchor) &&
                        tokenRegex.IsMatch(anchor.GetAttribute("href") ?? string.Empty));

                    if (!hasVisibleAnchor)
                    {
                        errors.Add(new(
                            EmailValidationSeverity.Error,
                            "Email.Validation.RequiredActionLinkMissing",
                            localizer["Email.Validation.RequiredActionLinkMissing", variable.Name],
                            language,
                            "html",
                            SuggestedFix: $"<a href=\"{{{{{variable.Name}}}}}\">...</a>"));
                    }
                }
                else if (inUncommentedHtml)
                {
                    // Ensure required visible text variable (e.g. OtpCode) is not exclusively inside hidden elements
                    var visibleElements = doc.Body?.QuerySelectorAll("*")
                        .Where(el => !IsHiddenElement(el) && tokenRegex.IsMatch(el.TextContent ?? string.Empty))
                        .ToList();

                    var anyHiddenMatch = doc.Body?.QuerySelectorAll("*")
                        .Any(el => IsHiddenElement(el) && tokenRegex.IsMatch(el.TextContent ?? string.Empty)) ?? false;

                    if (anyHiddenMatch && (visibleElements is null || visibleElements.Count == 0) && !inSubject)
                    {
                        errors.Add(new(
                            EmailValidationSeverity.Error,
                            "Email.Validation.HiddenRequiredVariable",
                            localizer["Email.Validation.HiddenRequiredVariable", variable.Name],
                            language,
                            "html"));
                    }
                }
            }
        }

        return new EmailTemplateValidationResultDto(errors.Count == 0, errors, warnings);
    }

    public string RenderSubject(
        EmailTemplateDefinition definition,
        string subjectTemplate,
        IReadOnlyDictionary<string, string?> variables)
    {
        var rendered = ValidPlaceholderRegex().Replace(subjectTemplate ?? string.Empty, match =>
        {
            var name = match.Groups[1].Value;
            if (!variables.TryGetValue(name, out var val) || val is null)
            {
                return string.Empty;
            }

            return val.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim();
        });

        return rendered.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal).Trim();
    }

    public string RenderHtml(
        EmailTemplateDefinition definition,
        string htmlTemplate,
        IReadOnlyDictionary<string, string?> variables)
    {
        var defByVar = definition.Variables.ToDictionary(v => v.Name, StringComparer.OrdinalIgnoreCase);
        var sanitizer = CreateEmailHtmlSanitizer();
        var sanitizedTemplate = sanitizer.Sanitize(htmlTemplate ?? string.Empty);

        var rendered = ValidPlaceholderRegex().Replace(sanitizedTemplate, match =>
        {
            var name = match.Groups[1].Value;
            if (!defByVar.TryGetValue(name, out var varDef))
            {
                return string.Empty;
            }

            if (!variables.TryGetValue(name, out var rawValue) || string.IsNullOrEmpty(rawValue))
            {
                return string.Empty;
            }

            if (varDef.Type is EmailVariableType.TrustedUrl or EmailVariableType.BrandingAssetUrl or EmailVariableType.SensitiveUrl)
            {
                return IsSafeUrl(rawValue) ? WebUtility.HtmlEncode(rawValue) : "#";
            }

            return WebUtility.HtmlEncode(rawValue);
        });

        return rendered;
    }

    public string ConvertHtmlToPlainText(string renderedHtml)
    {
        if (string.IsNullOrWhiteSpace(renderedHtml))
        {
            return string.Empty;
        }

        var doc = Parser.ParseDocument(renderedHtml);
        foreach (var hidden in doc.QuerySelectorAll("style, script, head, title").ToList())
        {
            hidden.Remove();
        }

        var sb = new StringBuilder();
        var links = new List<(string Text, string Href)>();

        if (doc.Body is not null)
        {
            ExtractText(doc.Body, sb, links);
        }

        var text = Regex.Replace(sb.ToString(), @"[ \t]+", " ");
        text = Regex.Replace(text, @"(\r?\n\s*){3,}", "\n\n").Trim();

        if (links.Count > 0)
        {
            var linkSb = new StringBuilder(text);
            linkSb.AppendLine();
            foreach (var (linkText, href) in links.Distinct())
            {
                if (!string.IsNullOrWhiteSpace(href) && IsSafeUrl(href))
                {
                    var label = string.IsNullOrWhiteSpace(linkText) ? href : $"{linkText}: {href}";
                    linkSb.AppendLine(label);
                }
            }
            return linkSb.ToString().Trim();
        }

        return text;
    }

    private void ValidatePlaceholders(
        EmailTemplateDefinition definition,
        string language,
        string field,
        string content,
        List<EmailValidationIssueDto> errors)
    {
        if (string.IsNullOrEmpty(content))
        {
            return;
        }

        var allowed = definition.Variables.Select(v => v.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (Match match in AnyBracePairRegex().Matches(content))
        {
            var valid = ValidPlaceholderRegex().Match(match.Value);
            if (!valid.Success || valid.Value != match.Value)
            {
                var (line, col) = GetLineColumn(content, match.Index);
                errors.Add(new(
                    EmailValidationSeverity.Error,
                    "Email.Validation.MalformedPlaceholder",
                    localizer["Email.Validation.MalformedPlaceholder", match.Value],
                    language,
                    field,
                    line,
                    col));
                continue;
            }

            var varName = valid.Groups[1].Value;
            if (!allowed.Contains(varName))
            {
                var (line, col) = GetLineColumn(content, match.Index);
                errors.Add(new(
                    EmailValidationSeverity.Error,
                    "Email.Validation.UnknownVariable",
                    localizer["Email.Validation.UnknownVariable", varName],
                    language,
                    field,
                    line,
                    col));
            }
        }

        // Detect unclosed {{ or stray }} outside matched {{...}}
        var stripped = AnyBracePairRegex().Replace(content, string.Empty);
        var strayIdx = stripped.IndexOf("{{", StringComparison.Ordinal);
        if (strayIdx < 0) strayIdx = stripped.IndexOf("}}", StringComparison.Ordinal);
        if (strayIdx >= 0)
        {
            errors.Add(new(
                EmailValidationSeverity.Error,
                "Email.Validation.MalformedPlaceholder",
                localizer["Email.Validation.MalformedPlaceholder", "{{ / }}"],
                language,
                field));
        }
    }

    private void InspectDangerousDom(
        AngleSharp.Html.Dom.IHtmlDocument doc,
        string language,
        string rawHtml,
        List<EmailValidationIssueDto> errors,
        List<EmailValidationIssueDto> warnings)
    {
        foreach (var el in doc.All)
        {
            if (DangerousTags.Contains(el.TagName))
            {
                errors.Add(new(
                    EmailValidationSeverity.Error,
                    "Email.Validation.UnsafeHtmlTag",
                    localizer["Email.Validation.UnsafeHtmlTag", el.TagName.ToLowerInvariant()],
                    language,
                    "html"));
            }

            if (el.TagName.Equals("meta", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(el.GetAttribute("http-equiv"), "refresh", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(new(
                    EmailValidationSeverity.Error,
                    "Email.Validation.UnsafeHtmlTag",
                    localizer["Email.Validation.UnsafeHtmlTag", "meta refresh"],
                    language,
                    "html"));
            }

            foreach (var attr in el.Attributes)
            {
                if (attr.Name.StartsWith("on", StringComparison.OrdinalIgnoreCase))
                {
                    errors.Add(new(
                        EmailValidationSeverity.Error,
                        "Email.Validation.UnsafeHtmlAttribute",
                        localizer["Email.Validation.UnsafeHtmlAttribute", attr.Name],
                        language,
                        "html"));
                }

                if (attr.Name.Equals("href", StringComparison.OrdinalIgnoreCase) ||
                    attr.Name.Equals("src", StringComparison.OrdinalIgnoreCase))
                {
                    var val = attr.Value?.Trim() ?? string.Empty;
                    if (!string.IsNullOrEmpty(val) &&
                        !ValidPlaceholderRegex().IsMatch(val) &&
                        !IsSafeUrl(val))
                    {
                        errors.Add(new(
                            EmailValidationSeverity.Error,
                            "Email.Validation.UnsafeUrl",
                            localizer["Email.Validation.UnsafeUrl", val],
                            language,
                            "html"));
                    }
                }

                if (attr.Name.Equals("style", StringComparison.OrdinalIgnoreCase))
                {
                    InspectCssSafety(attr.Value ?? string.Empty, language, errors, warnings);
                }
            }

            if (el.TagName.Equals("img", StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrWhiteSpace(el.GetAttribute("alt")))
            {
                warnings.Add(new(
                    EmailValidationSeverity.Warning,
                    "Email.Warning.MissingImageAlt",
                    localizer["Email.Warning.MissingImageAlt"],
                    language,
                    "html"));
            }

            var widthAttr = el.GetAttribute("width");
            if (int.TryParse(widthAttr, out var w) && w > 640)
            {
                warnings.Add(new(
                    EmailValidationSeverity.Warning,
                    "Email.Warning.WideLayout",
                    localizer["Email.Warning.WideLayout"],
                    language,
                    "html"));
            }
        }

        foreach (var styleEl in doc.QuerySelectorAll("style"))
        {
            InspectCssSafety(styleEl.TextContent ?? string.Empty, language, errors, warnings);
        }

        if (rawHtml.Contains("@media", StringComparison.OrdinalIgnoreCase))
        {
            warnings.Add(new(
                EmailValidationSeverity.Warning,
                "Email.Warning.LimitedCssSupport",
                localizer["Email.Warning.LimitedCssSupport", "@media"],
                language,
                "html"));
        }
    }

    private void InspectCssSafety(
        string css,
        string language,
        List<EmailValidationIssueDto> errors,
        List<EmailValidationIssueDto> warnings)
    {
        if (string.IsNullOrWhiteSpace(css)) return;

        if (css.Contains("expression(", StringComparison.OrdinalIgnoreCase) ||
            css.Contains("@import", StringComparison.OrdinalIgnoreCase) ||
            css.Contains("javascript:", StringComparison.OrdinalIgnoreCase) ||
            css.Contains("vbscript:", StringComparison.OrdinalIgnoreCase) ||
            css.Contains("data:", StringComparison.OrdinalIgnoreCase))
        {
            errors.Add(new(
                EmailValidationSeverity.Error,
                "Email.Validation.UnsafeCss",
                localizer["Email.Validation.UnsafeCss"],
                language,
                "html"));
        }

        if (css.Contains("display:flex", StringComparison.OrdinalIgnoreCase) ||
            css.Contains("display: flex", StringComparison.OrdinalIgnoreCase) ||
            css.Contains("display:grid", StringComparison.OrdinalIgnoreCase) ||
            css.Contains("display: grid", StringComparison.OrdinalIgnoreCase))
        {
            warnings.Add(new(
                EmailValidationSeverity.Warning,
                "Email.Warning.LimitedCssSupport",
                localizer["Email.Warning.LimitedCssSupport", "flexbox/grid"],
                language,
                "html"));
        }
    }

    private static bool IsHiddenElement(IElement element)
    {
        IElement? current = element;
        while (current is not null)
        {
            if (current.HasAttribute("hidden")) return true;
            var style = (current.GetAttribute("style") ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
            if (style.Contains("display:none", StringComparison.Ordinal) ||
                style.Contains("visibility:hidden", StringComparison.Ordinal) ||
                style.Contains("opacity:0", StringComparison.Ordinal) ||
                style.Contains("font-size:0", StringComparison.Ordinal))
            {
                return true;
            }
            current = current.ParentElement;
        }
        return false;
    }

    private static bool IsSafeUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        var trimmed = url.Trim();
        if (trimmed.StartsWith("/", StringComparison.Ordinal) && !trimmed.StartsWith("//", StringComparison.Ordinal))
        {
            return true;
        }

        return Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
               (uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase) ||
                uri.Scheme.Equals("http", StringComparison.OrdinalIgnoreCase));
    }

    private static HtmlSanitizer CreateEmailHtmlSanitizer()
    {
        var sanitizer = new HtmlSanitizer();
        sanitizer.AllowedTags.Add("html");
        sanitizer.AllowedTags.Add("head");
        sanitizer.AllowedTags.Add("body");
        sanitizer.AllowedTags.Add("style");
        sanitizer.AllowedAttributes.Add("dir");
        sanitizer.AllowedAttributes.Add("lang");
        sanitizer.AllowedAttributes.Add("role");
        sanitizer.AllowedAttributes.Add("cellpadding");
        sanitizer.AllowedAttributes.Add("cellspacing");
        sanitizer.AllowedAttributes.Add("border");
        sanitizer.AllowedAttributes.Add("align");
        sanitizer.AllowedAttributes.Add("valign");
        sanitizer.AllowedAttributes.Add("width");
        sanitizer.AllowedAttributes.Add("height");
        sanitizer.AllowedAttributes.Add("bgcolor");
        sanitizer.AllowedAttributes.Add("alt");
        sanitizer.AllowedSchemes.Clear();
        sanitizer.AllowedSchemes.Add("https");
        sanitizer.AllowedSchemes.Add("http");
        sanitizer.AllowedSchemes.Add("mailto");
        sanitizer.AllowDataAttributes = false;
        return sanitizer;
    }

    private static void ExtractText(INode node, StringBuilder sb, List<(string Text, string Href)> links)
    {
        if (node is IText textNode)
        {
            sb.Append(textNode.Data);
            return;
        }

        if (node is not IElement el) return;

        var tag = el.TagName.ToLowerInvariant();
        if (tag is "style" or "script" or "head") return;

        var isBlock = tag is "p" or "div" or "h1" or "h2" or "h3" or "h4" or "tr" or "li" or "br";
        if (tag == "br")
        {
            sb.AppendLine();
            return;
        }

        if (tag == "a")
        {
            var href = el.GetAttribute("href") ?? string.Empty;
            var linkText = el.TextContent?.Trim() ?? string.Empty;
            links.Add((linkText, href));
        }

        foreach (var child in el.ChildNodes)
        {
            ExtractText(child, sb, links);
        }

        if (isBlock)
        {
            sb.AppendLine();
        }
    }

    private static (int Line, int Column) GetLineColumn(string text, int index)
    {
        var line = 1;
        var col = 1;
        for (var i = 0; i < index && i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                line++;
                col = 1;
            }
            else
            {
                col++;
            }
        }
        return (line, col);
    }
}
