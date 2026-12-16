using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Resources;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities.Settings;

namespace Taboor_Application.Features.Settings.Legal;

public sealed record LegalDocumentSummaryDto(
    LegalDocumentCategory Category,
    string Slug,
    int? ActiveVersionNumber,
    bool HasDraft,
    DateTime? ActiveEffectiveAtUtc,
    DateTime? ActivePublishedAtUtc,
    DateTime UpdatedAtUtc,
    string PublicUrlPath,
    string ConcurrencyStamp);

public sealed record LegalDocumentVersionDto(
    Guid Id,
    LegalDocumentCategory Category,
    int VersionNumber,
    string TitleEn,
    string TitleAr,
    string HtmlEn,
    string HtmlAr,
    LegalRevisionType RevisionType,
    bool RequiresRenewedAcceptance,
    DateTime EffectiveAtUtc,
    DateTime PublishedAtUtc,
    string? PublishedByDisplayName,
    string? Summary,
    int AcceptanceCount);

public sealed record LegalDocumentDetailDto(
    LegalDocumentCategory Category,
    string Slug,
    int? ActiveVersionNumber,
    LegalDocumentVersionDto? ActiveVersion,
    string? DraftTitleEn,
    string? DraftTitleAr,
    string? DraftHtmlEn,
    string? DraftHtmlAr,
    LegalRevisionType DraftRevisionType,
    DateTime? DraftEffectiveAtUtc,
    string? DraftSummary,
    string PublicUrlPath,
    DateTime UpdatedAtUtc,
    string? UpdatedByDisplayName,
    string ConcurrencyStamp,
    string LegalReviewNotice);

public sealed record PublicLegalDocumentDto(
    LegalDocumentCategory Category,
    string Slug,
    int VersionNumber,
    string TitleEn,
    string TitleAr,
    string HtmlEn,
    string HtmlAr,
    LegalRevisionType RevisionType,
    bool RequiresRenewedAcceptance,
    DateTime EffectiveAtUtc,
    DateTime PublishedAtUtc);

public sealed record SaveLegalDraftRequest(
    string TitleEn,
    string TitleAr,
    string HtmlEn,
    string HtmlAr,
    LegalRevisionType RevisionType,
    DateTime? EffectiveAtUtc,
    string? Summary,
    string? ExpectedConcurrencyStamp);

public sealed record PublishLegalDocumentRequest(
    string? ExpectedConcurrencyStamp);

public sealed record RecordLegalAcceptanceRequest(
    string? Source);

public sealed record LegalAcceptanceDto(
    Guid Id,
    LegalDocumentCategory Category,
    int VersionNumber,
    DateTime AcceptedAtUtc);

public interface ILegalDocumentsService
{
    Task<IReadOnlyList<LegalDocumentSummaryDto>> GetAllSummariesAsync(CancellationToken ct = default);
    Task<LegalDocumentDetailDto> GetDetailAsync(LegalDocumentCategory category, CancellationToken ct = default);
    Task<LegalDocumentDetailDto> SaveDraftAsync(
        LegalDocumentCategory category,
        SaveLegalDraftRequest request,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);
    Task<LegalDocumentDetailDto> PublishAsync(
        LegalDocumentCategory category,
        string? expectedConcurrencyStamp,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);
    Task<IReadOnlyList<LegalDocumentVersionDto>> GetHistoryAsync(
        LegalDocumentCategory category,
        CancellationToken ct = default);
    Task<LegalDocumentDetailDto> RestoreVersionToDraftAsync(
        LegalDocumentCategory category,
        Guid versionId,
        string? expectedConcurrencyStamp,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);
    Task<PublicLegalDocumentDto> GetPublicDocumentAsync(string categoryOrSlug, CancellationToken ct = default);
    Task<LegalAcceptanceDto> RecordAcceptanceAsync(
        string categoryOrSlug,
        string userId,
        string? source,
        CancellationToken ct = default);
}

public sealed partial class LegalDocumentsService(
    IApplicationDbContext context,
    IAuditLogService auditLogService,
    IStringLocalizer<SettingsResources> localizer) : ILegalDocumentsService
{
    private static readonly LegalDocumentCategory[] AllCategories =
    [
        LegalDocumentCategory.TermsOfService,
        LegalDocumentCategory.PrivacyPolicy,
        LegalDocumentCategory.CookiePolicy,
        LegalDocumentCategory.RefundPolicy,
        LegalDocumentCategory.BusinessAgreement
    ];

    public async Task<IReadOnlyList<LegalDocumentSummaryDto>> GetAllSummariesAsync(CancellationToken ct = default)
    {
        var docs = await context.LegalDocuments
            .AsNoTracking()
            .ToDictionaryAsync(d => d.Category, ct);

        var activeVersionIds = docs.Values
            .Where(d => d.ActiveVersionId.HasValue)
            .Select(d => d.ActiveVersionId!.Value)
            .ToList();

        var versions = activeVersionIds.Count > 0
            ? await context.LegalDocumentVersions
                .AsNoTracking()
                .Where(v => activeVersionIds.Contains(v.Id))
                .ToDictionaryAsync(v => v.Id, ct)
            : new Dictionary<Guid, LegalDocumentVersion>();

        var result = new List<LegalDocumentSummaryDto>(AllCategories.Length);
        foreach (var cat in AllCategories)
        {
            var slug = ToSlug(cat);
            var publicUrl = $"/api/public/legal/{slug}";
            if (docs.TryGetValue(cat, out var doc))
            {
                versions.TryGetValue(doc.ActiveVersionId ?? Guid.Empty, out var activeVer);
                result.Add(new LegalDocumentSummaryDto(
                    cat,
                    slug,
                    doc.ActiveVersionNumber,
                    HasDraft: !string.IsNullOrWhiteSpace(doc.DraftHtmlEn) || !string.IsNullOrWhiteSpace(doc.DraftHtmlAr),
                    activeVer?.EffectiveAtUtc,
                    activeVer?.PublishedAtUtc,
                    doc.UpdatedAtUtc,
                    publicUrl,
                    doc.ConcurrencyStamp));
            }
            else
            {
                result.Add(new LegalDocumentSummaryDto(
                    cat, slug, null, false, null, null, DateTime.UtcNow, publicUrl, "initial"));
            }
        }

        return result;
    }

    public async Task<LegalDocumentDetailDto> GetDetailAsync(LegalDocumentCategory category, CancellationToken ct = default)
    {
        var doc = await context.LegalDocuments
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Category == category, ct);

        LegalDocumentVersionDto? activeVersionDto = null;
        if (doc?.ActiveVersionId is { } activeId)
        {
            var ver = await context.LegalDocumentVersions
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.Id == activeId, ct);
            if (ver is not null)
            {
                var accCount = await context.LegalDocumentAcceptances
                    .AsNoTracking()
                    .CountAsync(a => a.LegalDocumentVersionId == ver.Id, ct);
                activeVersionDto = ToVersionDto(ver, accCount);
            }
        }

        var slug = ToSlug(category);
        return new LegalDocumentDetailDto(
            category,
            slug,
            doc?.ActiveVersionNumber,
            activeVersionDto,
            doc?.DraftTitleEn,
            doc?.DraftTitleAr,
            doc?.DraftHtmlEn,
            doc?.DraftHtmlAr,
            doc?.DraftRevisionType ?? LegalRevisionType.Minor,
            doc?.DraftEffectiveAtUtc,
            doc?.DraftSummary,
            $"/api/public/legal/{slug}",
            doc?.UpdatedAtUtc ?? DateTime.UtcNow,
            doc?.UpdatedByDisplayName,
            doc?.ConcurrencyStamp ?? "initial",
            localizer["Legal.ReviewNotice"].Value);
    }

    public async Task<LegalDocumentDetailDto> SaveDraftAsync(
        LegalDocumentCategory category,
        SaveLegalDraftRequest request,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        ValidateDraftRequest(request);
        var sanitizedEn = SanitizeRichHtml(request.HtmlEn);
        var sanitizedAr = SanitizeRichHtml(request.HtmlAr);

        var doc = await context.LegalDocuments.FirstOrDefaultAsync(d => d.Category == category, ct);
        if (doc is null)
        {
            if (!string.IsNullOrWhiteSpace(request.ExpectedConcurrencyStamp) &&
                !string.Equals(request.ExpectedConcurrencyStamp, "initial", StringComparison.Ordinal))
            {
                throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
            }

            doc = LegalDocument.Create(category, actorUserId, actorDisplayName);
            context.LegalDocuments.Add(doc);
        }
        else
        {
            if (string.IsNullOrWhiteSpace(request.ExpectedConcurrencyStamp) ||
                !string.Equals(doc.ConcurrencyStamp, request.ExpectedConcurrencyStamp, StringComparison.Ordinal))
            {
                throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
            }
        }

        doc.UpdateDraft(
            request.TitleEn,
            request.TitleAr,
            sanitizedEn,
            sanitizedAr,
            request.RevisionType,
            request.EffectiveAtUtc,
            request.Summary,
            actorUserId,
            actorDisplayName);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Legal.DraftSaved",
            EntityType: "LegalDocument",
            EntityId: category.ToString(),
            ActorUserIdOverride: actorUserId,
            Metadata: new Dictionary<string, object?> { ["revisionType"] = request.RevisionType.ToString() },
            EventKey: HistoryEventKeys.PlatformSettingsUpdated,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: category.ToString()),
            saveChanges: false,
            ct: ct);
        await context.SaveChangesAsync(ct);

        return await GetDetailAsync(category, ct);
    }

    public async Task<LegalDocumentDetailDto> PublishAsync(
        LegalDocumentCategory category,
        string? expectedConcurrencyStamp,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        var doc = await context.LegalDocuments.FirstOrDefaultAsync(d => d.Category == category, ct)
            ?? throw AppException.Validation("Draft", localizer["Legal.Validation.DraftRequired"]);

        if (string.IsNullOrWhiteSpace(expectedConcurrencyStamp) ||
            !string.Equals(doc.ConcurrencyStamp, expectedConcurrencyStamp, StringComparison.Ordinal))
        {
            throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
        }

        if (string.IsNullOrWhiteSpace(doc.DraftTitleEn) ||
            string.IsNullOrWhiteSpace(doc.DraftTitleAr) ||
            string.IsNullOrWhiteSpace(doc.DraftHtmlEn) ||
            string.IsNullOrWhiteSpace(doc.DraftHtmlAr))
        {
            throw AppException.Validation("Draft", localizer["Legal.Validation.DraftRequired"]);
        }

        var nextVersionNumber = (await context.LegalDocumentVersions
            .AsNoTracking()
            .Where(v => v.LegalDocumentId == doc.Id)
            .MaxAsync(v => (int?)v.VersionNumber, ct) ?? 0) + 1;

        var version = LegalDocumentVersion.Create(
            doc.Id,
            category,
            nextVersionNumber,
            doc.DraftTitleEn,
            doc.DraftTitleAr,
            SanitizeRichHtml(doc.DraftHtmlEn),
            SanitizeRichHtml(doc.DraftHtmlAr),
            doc.DraftRevisionType,
            doc.DraftEffectiveAtUtc ?? DateTime.UtcNow,
            doc.DraftSummary,
            actorUserId,
            actorDisplayName);

        context.LegalDocumentVersions.Add(version);
        doc.SetActiveVersion(version, actorUserId, actorDisplayName);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Legal.VersionPublished",
            EntityType: "LegalDocument",
            EntityId: category.ToString(),
            ActorUserIdOverride: actorUserId,
            Metadata: new Dictionary<string, object?>
            {
                ["versionNumber"] = nextVersionNumber,
                ["revisionType"] = version.RevisionType.ToString(),
                ["requiresRenewedAcceptance"] = version.RequiresRenewedAcceptance
            },
            EventKey: HistoryEventKeys.PlatformSettingsUpdated,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: $"{category} v{nextVersionNumber}"),
            saveChanges: false,
            ct: ct);
        await context.SaveChangesAsync(ct);

        return await GetDetailAsync(category, ct);
    }

    public async Task<IReadOnlyList<LegalDocumentVersionDto>> GetHistoryAsync(
        LegalDocumentCategory category,
        CancellationToken ct = default)
    {
        var versions = await context.LegalDocumentVersions
            .AsNoTracking()
            .Where(v => v.Category == category)
            .OrderByDescending(v => v.VersionNumber)
            .ToListAsync(ct);

        var versionIds = versions.Select(v => v.Id).ToList();
        var counts = versionIds.Count > 0
            ? await context.LegalDocumentAcceptances
                .AsNoTracking()
                .Where(a => versionIds.Contains(a.LegalDocumentVersionId))
                .GroupBy(a => a.LegalDocumentVersionId)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count, ct)
            : new Dictionary<Guid, int>();

        return versions
            .Select(v => ToVersionDto(v, counts.GetValueOrDefault(v.Id, 0)))
            .ToList();
    }

    public async Task<LegalDocumentDetailDto> RestoreVersionToDraftAsync(
        LegalDocumentCategory category,
        Guid versionId,
        string? expectedConcurrencyStamp,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        var doc = await context.LegalDocuments.FirstOrDefaultAsync(d => d.Category == category, ct)
            ?? throw AppException.NotFound(localizer["Legal.NotFound"]);

        if (string.IsNullOrWhiteSpace(expectedConcurrencyStamp) ||
            !string.Equals(doc.ConcurrencyStamp, expectedConcurrencyStamp, StringComparison.Ordinal))
        {
            throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
        }

        var version = await context.LegalDocumentVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == versionId && v.Category == category, ct)
            ?? throw AppException.NotFound(localizer["Legal.VersionNotFound"]);

        doc.UpdateDraft(
            version.TitleEn,
            version.TitleAr,
            version.HtmlEn,
            version.HtmlAr,
            version.RevisionType,
            version.EffectiveAtUtc,
            version.Summary,
            actorUserId,
            actorDisplayName);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Legal.VersionRestoredToDraft",
            EntityType: "LegalDocument",
            EntityId: category.ToString(),
            ActorUserIdOverride: actorUserId,
            Metadata: new Dictionary<string, object?> { ["restoredVersionNumber"] = version.VersionNumber },
            EventKey: HistoryEventKeys.PlatformSettingsUpdated,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: $"{category} v{version.VersionNumber}"),
            saveChanges: false,
            ct: ct);
        await context.SaveChangesAsync(ct);

        return await GetDetailAsync(category, ct);
    }

    public async Task<PublicLegalDocumentDto> GetPublicDocumentAsync(string categoryOrSlug, CancellationToken ct = default)
    {
        var category = ParseCategoryOrSlug(categoryOrSlug);
        var doc = await context.LegalDocuments
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Category == category && d.ActiveVersionId != null, ct)
            ?? throw AppException.NotFound(localizer["Legal.NotPublished"]);

        var version = await context.LegalDocumentVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == doc.ActiveVersionId!.Value, ct)
            ?? throw AppException.NotFound(localizer["Legal.NotPublished"]);

        return new PublicLegalDocumentDto(
            category,
            ToSlug(category),
            version.VersionNumber,
            version.TitleEn,
            version.TitleAr,
            SanitizeRichHtml(version.HtmlEn),
            SanitizeRichHtml(version.HtmlAr),
            version.RevisionType,
            version.RequiresRenewedAcceptance,
            version.EffectiveAtUtc,
            version.PublishedAtUtc);
    }

    public async Task<LegalAcceptanceDto> RecordAcceptanceAsync(
        string categoryOrSlug,
        string userId,
        string? source,
        CancellationToken ct = default)
    {
        var category = ParseCategoryOrSlug(categoryOrSlug);
        var doc = await context.LegalDocuments
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Category == category && d.ActiveVersionId != null, ct)
            ?? throw AppException.NotFound(localizer["Legal.NotPublished"]);

        var existing = await context.LegalDocumentAcceptances
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.UserId == userId && a.LegalDocumentVersionId == doc.ActiveVersionId!.Value, ct);
        if (existing is not null)
        {
            return new LegalAcceptanceDto(existing.Id, existing.Category, existing.VersionNumber, existing.AcceptedAtUtc);
        }

        var acceptance = LegalDocumentAcceptance.Create(
            doc.Id,
            doc.ActiveVersionId!.Value,
            category,
            doc.ActiveVersionNumber!.Value,
            userId,
            source);

        context.LegalDocumentAcceptances.Add(acceptance);
        await context.SaveChangesAsync(ct);

        return new LegalAcceptanceDto(acceptance.Id, acceptance.Category, acceptance.VersionNumber, acceptance.AcceptedAtUtc);
    }

    public static string SanitizeRichHtml(string html)
    {
        if (string.IsNullOrWhiteSpace(html)) return string.Empty;
        var clean = ScriptOrDangerousTagRegex().Replace(html, string.Empty);
        clean = EventHandlerAttrRegex().Replace(clean, string.Empty);
        clean = DangerousUrlRegex().Replace(clean, "$1=\"#\"");
        return clean.Trim();
    }

    private void ValidateDraftRequest(SaveLegalDraftRequest request)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(request.TitleEn) || request.TitleEn.Trim().Length > 200)
            errors["titleEn"] = [localizer["Legal.Validation.TitleRequired"].Value];
        if (string.IsNullOrWhiteSpace(request.TitleAr) || request.TitleAr.Trim().Length > 200)
            errors["titleAr"] = [localizer["Legal.Validation.TitleRequired"].Value];
        if (string.IsNullOrWhiteSpace(request.HtmlEn))
            errors["htmlEn"] = [localizer["Legal.Validation.ContentRequired"].Value];
        if (string.IsNullOrWhiteSpace(request.HtmlAr))
            errors["htmlAr"] = [localizer["Legal.Validation.ContentRequired"].Value];
        if (errors.Count > 0)
        {
            throw new AppException(errors, "LEGAL_VALIDATION_FAILED");
        }
    }

    private static LegalDocumentCategory ParseCategoryOrSlug(string value)
    {
        if (Enum.TryParse<LegalDocumentCategory>(value, ignoreCase: true, out var cat))
            return cat;

        return value.Trim().ToLowerInvariant() switch
        {
            "terms" or "terms-of-service" => LegalDocumentCategory.TermsOfService,
            "privacy" or "privacy-policy" => LegalDocumentCategory.PrivacyPolicy,
            "cookies" or "cookie-policy" => LegalDocumentCategory.CookiePolicy,
            "refund" or "refund-policy" => LegalDocumentCategory.RefundPolicy,
            "business" or "business-agreement" => LegalDocumentCategory.BusinessAgreement,
            _ => throw AppException.NotFound("Legal document category not found.")
        };
    }

    public static string ToSlug(LegalDocumentCategory category) => category switch
    {
        LegalDocumentCategory.TermsOfService => "terms-of-service",
        LegalDocumentCategory.PrivacyPolicy => "privacy-policy",
        LegalDocumentCategory.CookiePolicy => "cookie-policy",
        LegalDocumentCategory.RefundPolicy => "refund-policy",
        LegalDocumentCategory.BusinessAgreement => "business-agreement",
        _ => category.ToString().ToLowerInvariant()
    };

    private static LegalDocumentVersionDto ToVersionDto(LegalDocumentVersion v, int acceptanceCount) =>
        new(
            v.Id,
            v.Category,
            v.VersionNumber,
            v.TitleEn,
            v.TitleAr,
            v.HtmlEn,
            v.HtmlAr,
            v.RevisionType,
            v.RequiresRenewedAcceptance,
            v.EffectiveAtUtc,
            v.PublishedAtUtc,
            v.PublishedByDisplayName,
            v.Summary,
            acceptanceCount);

    [GeneratedRegex(@"<\s*(script|iframe|object|embed|style|link|meta|base|svg)[^>]*>([\s\S]*?<\s*/\s*\1\s*>)?", RegexOptions.IgnoreCase)]
    private static partial Regex ScriptOrDangerousTagRegex();

    [GeneratedRegex(@"\s+on[a-z]+\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+)", RegexOptions.IgnoreCase)]
    private static partial Regex EventHandlerAttrRegex();

    [GeneratedRegex(@"(href|src)\s*=\s*(?:""\s*(?:javascript|vbscript|data)\s*:[^""]*""|'\s*(?:javascript|vbscript|data)\s*:[^']*')", RegexOptions.IgnoreCase)]
    private static partial Regex DangerousUrlRegex();
}
