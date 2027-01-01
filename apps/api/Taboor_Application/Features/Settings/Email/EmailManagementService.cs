using System.Data;
using System.Diagnostics;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Settings.General;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Resources;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities.Settings;

namespace Taboor_Application.Features.Settings.Email;

public sealed record RenderedEmailResult(
    string TemplateKey,
    int? EffectiveVersionNumber,
    bool IsDefaultTemplate,
    bool UsedFallback,
    string? FallbackReason,
    string Language,
    string Subject,
    string HtmlBody,
    string PlainTextBody);

public interface IEmailManagementService
{
    Task<EmailServiceStatusDto> GetServiceStatusAsync(CancellationToken ct = default);

    Task<EmailConnectionTestResultDto> TestConnectionAsync(
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);

    Task<IReadOnlyList<EmailTemplateCatalogItemDto>> GetCatalogAsync(CancellationToken ct = default);

    Task<EmailTemplateDetailDto> GetTemplateDetailAsync(string templateKey, CancellationToken ct = default);

    Task<EmailTemplateDetailDto> SaveDraftAsync(
        string templateKey,
        string? subjectEn,
        string? htmlEn,
        string? visualBlocksEnJson,
        string? subjectAr,
        string? htmlAr,
        string? visualBlocksArJson,
        string? expectedConcurrencyStamp,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);

    Task<EmailTemplateDetailDto> PublishTemplateAsync(
        string templateKey,
        string? expectedDraftConcurrencyStamp,
        string? publicationNote,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);

    Task<IReadOnlyList<EmailTemplateVersionSummaryDto>> GetVersionHistoryAsync(
        string templateKey,
        CancellationToken ct = default);

    Task<EmailTemplateVersionDetailDto> GetVersionDetailAsync(
        string templateKey,
        Guid versionId,
        CancellationToken ct = default);

    Task<EmailTemplateDetailDto> RestoreVersionToDraftAsync(
        string templateKey,
        Guid versionId,
        string? expectedDraftConcurrencyStamp,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);

    Task<EmailTemplateDetailDto> RestoreDefaultToDraftAsync(
        string templateKey,
        string? expectedDraftConcurrencyStamp,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);

    Task<EmailTemplateDetailDto> ActivateBundledDefaultAsync(
        string templateKey,
        string? expectedTemplateConcurrencyStamp,
        string? reason,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);

    Task<EmailTemplatePreviewDto> PreviewTemplateAsync(
        string templateKey,
        string language,
        string sourceMode,
        string? draftSubject,
        string? draftHtml,
        CancellationToken ct = default);

    Task<EmailDeliveryLogItemDto> SendTestEmailAsync(
        string templateKey,
        string recipientEmail,
        string language,
        string sourceMode,
        string? draftSubject,
        string? draftHtml,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default);

    Task<EmailDeliveryLogsPageDto> GetDeliveryLogsAsync(
        string? templateKey,
        string? language,
        EmailDeliveryStatus? status,
        bool? isTest,
        bool? usedFallback,
        DateTime? fromUtc,
        DateTime? toUtc,
        string? search,
        int pageNumber,
        int pageSize,
        bool canViewRecipientDetails,
        CancellationToken ct = default);

    Task<RenderedEmailResult> RenderOperationalEmailAsync(
        string templateKey,
        string language,
        IReadOnlyDictionary<string, string?> runtimeVariables,
        CancellationToken ct = default);

    Task RecordDeliveryAsync(
        RenderedEmailResult rendered,
        string recipientEmail,
        string deliveryPurpose,
        bool isTest,
        bool succeeded,
        string? failureCategory,
        string? safeFailureSummary,
        string? correlationId,
        CancellationToken ct = default);

    Task SendTemplatedEmailAsync(
        string templateKey,
        string recipientEmail,
        string language,
        IReadOnlyDictionary<string, string?> runtimeVariables,
        string deliveryPurpose,
        string? correlationId = null,
        CancellationToken ct = default);
}

public sealed class EmailManagementService(
    IApplicationDbContext context,
    IPlatformSettingsService platformSettingsService,
    IEmailTemplateEngine engine,
    IEmailSender emailSender,
    IAuditLogService auditLogService,
    IMemoryCache cache,
    IConfiguration configuration,
    IStringLocalizer<SettingsResources> localizer,
    ILogger<EmailManagementService> logger) : IEmailManagementService
{
    private static readonly TimeSpan TemplateCacheTtl = TimeSpan.FromMinutes(5);
    private sealed record CachedActiveTemplate(
        int? VersionNumber,
        int ContractVersion,
        string? SubjectEn,
        string? HtmlEn,
        string? SubjectAr,
        string? HtmlAr);

    private static string CacheKey(string templateKey) => $"email_template_active::{templateKey.ToLowerInvariant()}";

    public async Task<EmailServiceStatusDto> GetServiceStatusAsync(CancellationToken ct = default)
    {
        var emailSettings = await platformSettingsService.GetEmailSettingsAsync(ct);
        var generalSettings = await platformSettingsService.GetGeneralSettingsAsync(ct);

        var host = configuration["GoogleSMTP:Host"] ?? "smtp.gmail.com";
        var port = configuration.GetValue<int>("GoogleSMTP:Port", 587);
        var username = configuration["GoogleSMTP:Username"] ?? string.Empty;
        var password = configuration["GoogleSMTP:Password"] ?? string.Empty;
        var useSsl = configuration.GetValue<bool>("GoogleSMTP:UseSsl", true);

        var credentialsConfigured = !string.IsNullOrWhiteSpace(username) && !string.IsNullOrWhiteSpace(password);
        var effectiveSenderEmail = emailSettings.ResolveSenderEmail(username);
        var senderDiffers = !string.IsNullOrWhiteSpace(emailSettings.SenderEmail) &&
                            !string.IsNullOrWhiteSpace(username) &&
                            !string.Equals(emailSettings.SenderEmail.Trim(), username.Trim(), StringComparison.OrdinalIgnoreCase);

        var lastSuccess = await context.EmailDeliveryLogs
            .AsNoTracking()
            .Where(l => l.Status == EmailDeliveryStatus.Submitted)
            .OrderByDescending(l => l.SubmittedAtUtc)
            .Select(l => l.SubmittedAtUtc)
            .FirstOrDefaultAsync(ct);

        var lastFailure = await context.EmailDeliveryLogs
            .AsNoTracking()
            .Where(l => l.Status == EmailDeliveryStatus.Failed)
            .OrderByDescending(l => l.CreatedAtUtc)
            .Select(l => (DateTime?)l.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);

        var templateRows = await context.EmailTemplates
            .AsNoTracking()
            .Select(t => new { t.ActiveVersionId, HasDraft = t.Draft != null })
            .ToListAsync(ct);

        var effectiveStatus = !credentialsConfigured
            ? "NotConfigured"
            : lastFailure.HasValue && (!lastSuccess.HasValue || lastFailure.Value > lastSuccess.Value)
                ? "TemporarilyUnavailable"
                : lastSuccess.HasValue
                    ? "ConnectionVerified"
                    : "Configured";

        return new EmailServiceStatusDto(
            IsConfigured: !string.IsNullOrWhiteSpace(host) && port > 0,
            ProviderName: host.Contains("gmail", StringComparison.OrdinalIgnoreCase) ? "Google SMTP" : "SMTP",
            Host: host,
            Port: port,
            SecurityMode: useSsl ? "STARTTLS" : "None",
            CredentialsConfigured: credentialsConfigured,
            MaskedUsername: MaskEmail(username),
            EffectiveSenderNameEn: emailSettings.ResolveSenderName("en", generalSettings),
            EffectiveSenderNameAr: emailSettings.ResolveSenderName("ar", generalSettings),
            EffectiveSenderEmail: effectiveSenderEmail,
            ReplyToEmail: emailSettings.ReplyToEmail,
            SenderDiffersFromSmtpMailbox: senderDiffers,
            EffectiveStatus: effectiveStatus,
            LastSuccessfulSubmissionUtc: lastSuccess,
            LastFailedSubmissionUtc: lastFailure,
            RegisteredTemplatesCount: EmailTemplateRegistry.All.Count,
            CustomPublishedTemplatesCount: templateRows.Count(r => r.ActiveVersionId.HasValue),
            DraftTemplatesCount: templateRows.Count(r => r.HasDraft));
    }

    public async Task<EmailConnectionTestResultDto> TestConnectionAsync(
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        var host = configuration["GoogleSMTP:Host"] ?? "smtp.gmail.com";
        var port = configuration.GetValue<int>("GoogleSMTP:Port", 587);
        var username = configuration["GoogleSMTP:Username"] ?? string.Empty;
        var password = configuration["GoogleSMTP:Password"] ?? string.Empty;
        var useSsl = configuration.GetValue<bool>("GoogleSMTP:UseSsl", true);
        var securityMode = useSsl ? "STARTTLS" : "None";

        var sw = Stopwatch.StartNew();
        bool success;
        string status;
        string message;

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            sw.Stop();
            success = false;
            status = "NotConfigured";
            message = localizer["Email.Connection.NotConfigured"];
        }
        else
        {
            try
            {
                using var client = new SmtpClient { Timeout = 10_000 };
                var socketOptions = useSsl ? SecureSocketOptions.StartTls : SecureSocketOptions.None;
                await client.ConnectAsync(host, port, socketOptions, ct);
                await client.AuthenticateAsync(username, password, ct);
                await client.DisconnectAsync(true, ct);
                sw.Stop();
                success = true;
                status = "ConnectionVerified";
                message = localizer["Email.Connection.Success"];
            }
            catch (AuthenticationException)
            {
                sw.Stop();
                success = false;
                status = "AuthenticationFailed";
                message = localizer["Email.Connection.AuthFailed"];
            }
            catch (Exception)
            {
                sw.Stop();
                success = false;
                status = "TemporarilyUnavailable";
                message = localizer["Email.Connection.Failed"];
            }
        }

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Email.ConnectionTested",
            EntityType: "EmailConfiguration",
            EntityId: "smtp",
            ActorUserIdOverride: actorUserId,
            Metadata: new Dictionary<string, object?>
            {
                ["status"] = status,
                ["host"] = host,
                ["port"] = port,
                ["durationMs"] = sw.ElapsedMilliseconds
            },
            Outcome: success ? "Success" : "Failed",
            EventKey: HistoryEventKeys.PlatformSettingsUpdated,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: actorDisplayName ?? "SMTP Connection"),
            saveChanges: true,
            ct: ct);

        return new EmailConnectionTestResultDto(
            success,
            status,
            message,
            host,
            port,
            securityMode,
            DateTime.UtcNow,
            sw.ElapsedMilliseconds);
    }

    public async Task<IReadOnlyList<EmailTemplateCatalogItemDto>> GetCatalogAsync(CancellationToken ct = default)
    {
        var dbRows = await context.EmailTemplates
            .AsNoTracking()
            .Select(t => new
            {
                t.TemplateKey,
                t.ActiveVersionId,
                t.ActiveVersionNumber,
                t.ContractVersion,
                t.UpdatedAtUtc,
                t.UpdatedByDisplayName,
                HasDraft = t.Draft != null,
                DraftUpdatedAtUtc = t.Draft != null ? (DateTime?)t.Draft.UpdatedAtUtc : null,
                DraftUpdatedBy = t.Draft != null ? t.Draft.UpdatedByDisplayName : null,
                PublishedAt = t.Versions
                    .Where(v => v.Id == t.ActiveVersionId)
                    .Select(v => (DateTime?)v.PublishedAtUtc)
                    .FirstOrDefault(),
                PublishedBy = t.Versions
                    .Where(v => v.Id == t.ActiveVersionId)
                    .Select(v => v.PublishedByDisplayName)
                    .FirstOrDefault(),
                ActiveContractVersion = t.Versions
                    .Where(v => v.Id == t.ActiveVersionId)
                    .Select(v => (int?)v.ContractVersion)
                    .FirstOrDefault()
            })
            .ToListAsync(ct);

        var byKey = dbRows.ToDictionary(r => r.TemplateKey, StringComparer.OrdinalIgnoreCase);

        return EmailTemplateRegistry.All.Select(def =>
        {
            byKey.TryGetValue(def.TemplateKey, out var row);
            var hasPublished = row?.ActiveVersionId.HasValue == true;
            var hasDraft = row?.HasDraft == true;
            var effectiveStatus = hasPublished ? "Published" : hasDraft ? "Draft" : "Default";
            var hasContractWarning =
                (row?.ActiveContractVersion.HasValue == true && row.ActiveContractVersion.Value != def.ContractVersion) ||
                (hasDraft && row!.ContractVersion != def.ContractVersion);

            return new EmailTemplateCatalogItemDto(
                TemplateKey: def.TemplateKey,
                Category: def.Category,
                Title: localizer[def.TitleKey],
                Description: localizer[def.DescriptionKey],
                TriggerOperation: def.TriggerOperation,
                ContractVersion: def.ContractVersion,
                IsSecurityCritical: def.IsSecurityCritical,
                SupportsCustomization: def.SupportsCustomization,
                EffectiveStatus: effectiveStatus,
                ActiveVersionNumber: row?.ActiveVersionNumber,
                HasDraft: hasDraft,
                HasContractWarning: hasContractWarning,
                LastUpdatedAtUtc: row?.DraftUpdatedAtUtc ?? row?.UpdatedAtUtc,
                LastUpdatedByDisplayName: row?.DraftUpdatedBy ?? row?.UpdatedByDisplayName,
                LastPublishedAtUtc: row?.PublishedAt,
                LastPublishedByDisplayName: row?.PublishedBy);
        }).ToList();
    }

    public async Task<EmailTemplateDetailDto> GetTemplateDetailAsync(string templateKey, CancellationToken ct = default)
    {
        var def = RequireRegisteredTemplate(templateKey);
        var entity = await context.EmailTemplates
            .AsNoTracking()
            .Include(t => t.Draft)
            .FirstOrDefaultAsync(t => t.TemplateKey == def.TemplateKey, ct);

        EmailTemplatePublishedDto? publishedDto = null;
        if (entity?.ActiveVersionId is Guid activeVersionId)
        {
            var version = await context.EmailTemplateVersions
                .AsNoTracking()
                .FirstOrDefaultAsync(v => v.Id == activeVersionId, ct);

            if (version is not null)
            {
                publishedDto = new EmailTemplatePublishedDto(
                    version.Id,
                    version.VersionNumber,
                    version.ContractVersion,
                    version.SubjectEn,
                    version.HtmlEn,
                    version.VisualBlocksEnJson,
                    version.SubjectAr,
                    version.HtmlAr,
                    version.VisualBlocksArJson,
                    version.PublicationNote,
                    version.PublishedAtUtc,
                    version.PublishedByDisplayName);
            }
        }

        EmailTemplateDraftDto? draftDto = null;
        EmailTemplateValidationResultDto? draftValidation = null;
        if (entity?.Draft is { } d)
        {
            draftDto = new EmailTemplateDraftDto(
                d.SubjectEn,
                d.HtmlEn,
                d.VisualBlocksEnJson,
                d.SubjectAr,
                d.HtmlAr,
                d.VisualBlocksArJson,
                d.ContractVersion,
                d.UpdatedAtUtc,
                d.UpdatedByDisplayName,
                d.ConcurrencyStamp);
            draftValidation = engine.ValidateDraft(
                def, d.SubjectEn, d.HtmlEn, d.SubjectAr, d.HtmlAr, requireBothComplete: false);
        }

        var effectiveStatus = publishedDto is not null ? "Published" : draftDto is not null ? "Draft" : "Default";
        var variables = def.Variables.Select(v => new EmailVariableContractDto(
            v.Name,
            v.Type,
            v.Required,
            v.IsSensitive,
            localizer[v.DescriptionKey],
            v.SampleValueEn)).ToList();

        return new EmailTemplateDetailDto(
            TemplateKey: def.TemplateKey,
            Category: def.Category,
            Title: localizer[def.TitleKey],
            Description: localizer[def.DescriptionKey],
            TriggerOperation: def.TriggerOperation,
            ContractVersion: def.ContractVersion,
            IsSecurityCritical: def.IsSecurityCritical,
            SupportsCustomization: def.SupportsCustomization,
            EffectiveStatus: effectiveStatus,
            DefaultSubjectEn: def.DefaultSubjectEn,
            DefaultHtmlEn: def.DefaultHtmlEn,
            DefaultSubjectAr: def.DefaultSubjectAr,
            DefaultHtmlAr: def.DefaultHtmlAr,
            Draft: draftDto,
            Published: publishedDto,
            Variables: variables,
            DraftValidation: draftValidation);
    }

    public async Task<EmailTemplateDetailDto> SaveDraftAsync(
        string templateKey,
        string? subjectEn,
        string? htmlEn,
        string? visualBlocksEnJson,
        string? subjectAr,
        string? htmlAr,
        string? visualBlocksArJson,
        string? expectedConcurrencyStamp,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        var def = RequireRegisteredTemplate(templateKey);
        var validation = engine.ValidateDraft(def, subjectEn, htmlEn, subjectAr, htmlAr, requireBothComplete: false);
        if (!validation.IsValid)
        {
            throw ToValidationException(validation);
        }

        var entity = await context.EmailTemplates
            .Include(t => t.Draft)
            .FirstOrDefaultAsync(t => t.TemplateKey == def.TemplateKey, ct);

        bool isNewDraft;
        if (entity is null)
        {
            entity = EmailTemplate.Create(def.TemplateKey, def.ContractVersion, actorUserId, actorDisplayName);
            context.EmailTemplates.Add(entity);
            var draft = EmailTemplateDraft.Create(
                entity.Id, def.TemplateKey, def.ContractVersion,
                subjectEn, htmlEn, visualBlocksEnJson,
                subjectAr, htmlAr, visualBlocksArJson,
                actorUserId, actorDisplayName);
            context.EmailTemplateDrafts.Add(draft);
            isNewDraft = true;
        }
        else if (entity.Draft is null)
        {
            if (!string.IsNullOrWhiteSpace(expectedConcurrencyStamp) &&
                !string.Equals(entity.ConcurrencyStamp, expectedConcurrencyStamp, StringComparison.Ordinal))
            {
                throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
            }

            var draft = EmailTemplateDraft.Create(
                entity.Id, def.TemplateKey, def.ContractVersion,
                subjectEn, htmlEn, visualBlocksEnJson,
                subjectAr, htmlAr, visualBlocksArJson,
                actorUserId, actorDisplayName);
            context.EmailTemplateDrafts.Add(draft);
            isNewDraft = true;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(expectedConcurrencyStamp) ||
                !string.Equals(entity.Draft.ConcurrencyStamp, expectedConcurrencyStamp, StringComparison.Ordinal))
            {
                throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
            }

            var noChanges =
                string.Equals(entity.Draft.SubjectEn ?? "", subjectEn?.Trim() ?? "", StringComparison.Ordinal) &&
                string.Equals(entity.Draft.HtmlEn ?? "", htmlEn ?? "", StringComparison.Ordinal) &&
                string.Equals(entity.Draft.VisualBlocksEnJson ?? "", visualBlocksEnJson ?? "", StringComparison.Ordinal) &&
                string.Equals(entity.Draft.SubjectAr ?? "", subjectAr?.Trim() ?? "", StringComparison.Ordinal) &&
                string.Equals(entity.Draft.HtmlAr ?? "", htmlAr ?? "", StringComparison.Ordinal) &&
                string.Equals(entity.Draft.VisualBlocksArJson ?? "", visualBlocksArJson ?? "", StringComparison.Ordinal);

            if (noChanges)
            {
                return await GetTemplateDetailAsync(def.TemplateKey, ct);
            }

            entity.Draft.Update(
                def.ContractVersion,
                subjectEn, htmlEn, visualBlocksEnJson,
                subjectAr, htmlAr, visualBlocksArJson,
                actorUserId, actorDisplayName);
            isNewDraft = false;
        }

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: isNewDraft ? "Email.TemplateDraftCreated" : "Email.TemplateDraftUpdated",
            EntityType: "EmailTemplate",
            EntityId: def.TemplateKey,
            ActorUserIdOverride: actorUserId,
            Metadata: new Dictionary<string, object?> { ["templateKey"] = def.TemplateKey },
            EventKey: HistoryEventKeys.PlatformSettingsUpdated,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: localizer[def.TitleKey]),
            saveChanges: false,
            ct: ct);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
        }

        return await GetTemplateDetailAsync(def.TemplateKey, ct);
    }

    public async Task<EmailTemplateDetailDto> PublishTemplateAsync(
        string templateKey,
        string? expectedDraftConcurrencyStamp,
        string? publicationNote,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        var def = RequireRegisteredTemplate(templateKey);

        await using var tx = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var entity = await context.EmailTemplates
            .Include(t => t.Draft)
            .FirstOrDefaultAsync(t => t.TemplateKey == def.TemplateKey, ct);

        if (entity?.Draft is null)
        {
            throw AppException.Validation("Draft", localizer["Email.Validation.NoDraftToPublish"]);
        }

        if (string.IsNullOrWhiteSpace(expectedDraftConcurrencyStamp) ||
            !string.Equals(entity.Draft.ConcurrencyStamp, expectedDraftConcurrencyStamp, StringComparison.Ordinal))
        {
            throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
        }

        var validation = engine.ValidateDraft(
            def,
            entity.Draft.SubjectEn,
            entity.Draft.HtmlEn,
            entity.Draft.SubjectAr,
            entity.Draft.HtmlAr,
            requireBothComplete: true);

        if (!validation.IsValid)
        {
            throw ToValidationException(validation);
        }

        // Verify rendering with safe sample variables succeeds for both EN and AR
        _ = engine.RenderHtml(def, entity.Draft.HtmlEn!, BuildSampleVariables(def, "en", null));
        _ = engine.RenderHtml(def, entity.Draft.HtmlAr!, BuildSampleVariables(def, "ar", null));

        var maxVersion = await context.EmailTemplateVersions
            .Where(v => v.EmailTemplateId == entity.Id)
            .Select(v => (int?)v.VersionNumber)
            .MaxAsync(ct) ?? 0;

        var newVersion = EmailTemplateVersion.Create(
            entity.Id,
            def.TemplateKey,
            maxVersion + 1,
            def.ContractVersion,
            entity.Draft.SubjectEn!,
            entity.Draft.HtmlEn!,
            entity.Draft.VisualBlocksEnJson,
            entity.Draft.SubjectAr!,
            entity.Draft.HtmlAr!,
            entity.Draft.VisualBlocksArJson,
            publicationNote,
            actorUserId,
            actorDisplayName);

        context.EmailTemplateVersions.Add(newVersion);
        entity.SetActiveVersion(newVersion, actorUserId, actorDisplayName);
        context.EmailTemplateDrafts.Remove(entity.Draft);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Email.TemplatePublished",
            EntityType: "EmailTemplate",
            EntityId: def.TemplateKey,
            ActorUserIdOverride: actorUserId,
            Metadata: new Dictionary<string, object?>
            {
                ["templateKey"] = def.TemplateKey,
                ["versionNumber"] = newVersion.VersionNumber
            },
            Reason: publicationNote,
            EventKey: HistoryEventKeys.PlatformSettingsUpdated,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: localizer[def.TitleKey]),
            saveChanges: false,
            ct: ct);

        try
        {
            await context.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync(ct);
            throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
        }

        cache.Remove(CacheKey(def.TemplateKey));
        return await GetTemplateDetailAsync(def.TemplateKey, ct);
    }

    public async Task<IReadOnlyList<EmailTemplateVersionSummaryDto>> GetVersionHistoryAsync(
        string templateKey,
        CancellationToken ct = default)
    {
        var def = RequireRegisteredTemplate(templateKey);
        var activeVersionId = await context.EmailTemplates
            .AsNoTracking()
            .Where(t => t.TemplateKey == def.TemplateKey)
            .Select(t => t.ActiveVersionId)
            .FirstOrDefaultAsync(ct);

        return await context.EmailTemplateVersions
            .AsNoTracking()
            .Where(v => v.TemplateKey == def.TemplateKey)
            .OrderByDescending(v => v.VersionNumber)
            .Select(v => new EmailTemplateVersionSummaryDto(
                v.Id,
                v.VersionNumber,
                v.ContractVersion,
                activeVersionId.HasValue && v.Id == activeVersionId.Value,
                v.SubjectEn,
                v.SubjectAr,
                v.PublicationNote,
                v.PublishedAtUtc,
                v.PublishedByDisplayName))
            .ToListAsync(ct);
    }

    public async Task<EmailTemplateVersionDetailDto> GetVersionDetailAsync(
        string templateKey,
        Guid versionId,
        CancellationToken ct = default)
    {
        var def = RequireRegisteredTemplate(templateKey);
        var activeVersionId = await context.EmailTemplates
            .AsNoTracking()
            .Where(t => t.TemplateKey == def.TemplateKey)
            .Select(t => t.ActiveVersionId)
            .FirstOrDefaultAsync(ct);

        var version = await context.EmailTemplateVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.TemplateKey == def.TemplateKey && v.Id == versionId, ct)
            ?? throw AppException.NotFound(localizer["Email.Template.VersionNotFound"]);

        return new EmailTemplateVersionDetailDto(
            version.Id,
            version.TemplateKey,
            version.VersionNumber,
            version.ContractVersion,
            activeVersionId.HasValue && version.Id == activeVersionId.Value,
            version.SubjectEn,
            version.HtmlEn,
            version.VisualBlocksEnJson,
            version.SubjectAr,
            version.HtmlAr,
            version.VisualBlocksArJson,
            version.PublicationNote,
            version.PublishedAtUtc,
            version.PublishedByDisplayName);
    }

    public async Task<EmailTemplateDetailDto> RestoreVersionToDraftAsync(
        string templateKey,
        Guid versionId,
        string? expectedDraftConcurrencyStamp,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        var def = RequireRegisteredTemplate(templateKey);
        var version = await context.EmailTemplateVersions
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.TemplateKey == def.TemplateKey && v.Id == versionId, ct)
            ?? throw AppException.NotFound(localizer["Email.Template.VersionNotFound"]);

        var entity = await context.EmailTemplates
            .Include(t => t.Draft)
            .FirstAsync(t => t.TemplateKey == def.TemplateKey, ct);

        if (entity.Draft is not null)
        {
            if (string.IsNullOrWhiteSpace(expectedDraftConcurrencyStamp) ||
                !string.Equals(entity.Draft.ConcurrencyStamp, expectedDraftConcurrencyStamp, StringComparison.Ordinal))
            {
                throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
            }

            entity.Draft.Update(
                def.ContractVersion,
                version.SubjectEn, version.HtmlEn, version.VisualBlocksEnJson,
                version.SubjectAr, version.HtmlAr, version.VisualBlocksArJson,
                actorUserId, actorDisplayName);
        }
        else
        {
            var draft = EmailTemplateDraft.Create(
                entity.Id, def.TemplateKey, def.ContractVersion,
                version.SubjectEn, version.HtmlEn, version.VisualBlocksEnJson,
                version.SubjectAr, version.HtmlAr, version.VisualBlocksArJson,
                actorUserId, actorDisplayName);
            context.EmailTemplateDrafts.Add(draft);
        }

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Email.TemplateVersionRestoredToDraft",
            EntityType: "EmailTemplate",
            EntityId: def.TemplateKey,
            ActorUserIdOverride: actorUserId,
            Metadata: new Dictionary<string, object?>
            {
                ["templateKey"] = def.TemplateKey,
                ["restoredVersionNumber"] = version.VersionNumber
            },
            EventKey: HistoryEventKeys.PlatformSettingsUpdated,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: localizer[def.TitleKey]),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);
        return await GetTemplateDetailAsync(def.TemplateKey, ct);
    }

    public async Task<EmailTemplateDetailDto> RestoreDefaultToDraftAsync(
        string templateKey,
        string? expectedDraftConcurrencyStamp,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        var def = RequireRegisteredTemplate(templateKey);
        var entity = await context.EmailTemplates
            .Include(t => t.Draft)
            .FirstOrDefaultAsync(t => t.TemplateKey == def.TemplateKey, ct);

        if (entity is null)
        {
            entity = EmailTemplate.Create(def.TemplateKey, def.ContractVersion, actorUserId, actorDisplayName);
            context.EmailTemplates.Add(entity);
        }

        if (entity.Draft is not null)
        {
            if (string.IsNullOrWhiteSpace(expectedDraftConcurrencyStamp) ||
                !string.Equals(entity.Draft.ConcurrencyStamp, expectedDraftConcurrencyStamp, StringComparison.Ordinal))
            {
                throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
            }

            entity.Draft.Update(
                def.ContractVersion,
                def.DefaultSubjectEn, def.DefaultHtmlEn, null,
                def.DefaultSubjectAr, def.DefaultHtmlAr, null,
                actorUserId, actorDisplayName);
        }
        else
        {
            var draft = EmailTemplateDraft.Create(
                entity.Id, def.TemplateKey, def.ContractVersion,
                def.DefaultSubjectEn, def.DefaultHtmlEn, null,
                def.DefaultSubjectAr, def.DefaultHtmlAr, null,
                actorUserId, actorDisplayName);
            context.EmailTemplateDrafts.Add(draft);
        }

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Email.TemplateDefaultRestoredToDraft",
            EntityType: "EmailTemplate",
            EntityId: def.TemplateKey,
            ActorUserIdOverride: actorUserId,
            Metadata: new Dictionary<string, object?> { ["templateKey"] = def.TemplateKey },
            EventKey: HistoryEventKeys.PlatformSettingsUpdated,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: localizer[def.TitleKey]),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);
        return await GetTemplateDetailAsync(def.TemplateKey, ct);
    }

    public async Task<EmailTemplateDetailDto> ActivateBundledDefaultAsync(
        string templateKey,
        string? expectedTemplateConcurrencyStamp,
        string? reason,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        var def = RequireRegisteredTemplate(templateKey);
        var entity = await context.EmailTemplates
            .FirstOrDefaultAsync(t => t.TemplateKey == def.TemplateKey, ct);

        if (entity is null || entity.ActiveVersionId is null)
        {
            return await GetTemplateDetailAsync(def.TemplateKey, ct);
        }

        if (!string.IsNullOrWhiteSpace(expectedTemplateConcurrencyStamp) &&
            !string.Equals(entity.ConcurrencyStamp, expectedTemplateConcurrencyStamp, StringComparison.Ordinal))
        {
            throw AppException.Conflict(localizer["Validation.ConcurrencyConflict"]);
        }

        var previousVersion = entity.ActiveVersionNumber;
        entity.ClearActiveVersion(def.ContractVersion, actorUserId, actorDisplayName);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Email.TemplateDefaultActivated",
            EntityType: "EmailTemplate",
            EntityId: def.TemplateKey,
            ActorUserIdOverride: actorUserId,
            Metadata: new Dictionary<string, object?>
            {
                ["templateKey"] = def.TemplateKey,
                ["previousActiveVersionNumber"] = previousVersion
            },
            Reason: reason,
            EventKey: HistoryEventKeys.PlatformSettingsReset,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: localizer[def.TitleKey]),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);
        cache.Remove(CacheKey(def.TemplateKey));
        return await GetTemplateDetailAsync(def.TemplateKey, ct);
    }

    public async Task<EmailTemplatePreviewDto> PreviewTemplateAsync(
        string templateKey,
        string language,
        string sourceMode,
        string? draftSubject,
        string? draftHtml,
        CancellationToken ct = default)
    {
        var def = RequireRegisteredTemplate(templateKey);
        var normalizedLang = string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase) ? "ar" : "en";
        var (subjectTpl, htmlTpl) = await ResolveSourceContentAsync(def, normalizedLang, sourceMode, draftSubject, draftHtml, ct);

        var validation = engine.ValidateVariant(def, normalizedLang, subjectTpl, htmlTpl, requireComplete: true);
        var general = await platformSettingsService.GetGeneralSettingsAsync(ct);
        var vars = BuildSampleVariables(def, normalizedLang, general);

        var renderedSubject = engine.RenderSubject(def, subjectTpl, vars);
        var renderedHtml = engine.RenderHtml(def, htmlTpl, vars);
        var plainText = engine.ConvertHtmlToPlainText(renderedHtml);

        return new EmailTemplatePreviewDto(
            def.TemplateKey,
            normalizedLang,
            sourceMode,
            renderedSubject,
            renderedHtml,
            plainText,
            validation);
    }

    public async Task<EmailDeliveryLogItemDto> SendTestEmailAsync(
        string templateKey,
        string recipientEmail,
        string language,
        string sourceMode,
        string? draftSubject,
        string? draftHtml,
        string? actorUserId,
        string? actorDisplayName,
        CancellationToken ct = default)
    {
        var def = RequireRegisteredTemplate(templateKey);
        var normalizedLang = string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase) ? "ar" : "en";
        var rateKey = $"email_test_rate::{actorUserId ?? "anon"}";
        var recentCount = cache.Get<int>(rateKey);
        if (recentCount >= 10)
        {
            throw AppException.TooManyRequests(localizer["Email.Test.RateLimited"], 600);
        }

        var (subjectTpl, htmlTpl) = await ResolveSourceContentAsync(def, normalizedLang, sourceMode, draftSubject, draftHtml, ct);
        var validation = engine.ValidateVariant(def, normalizedLang, subjectTpl, htmlTpl, requireComplete: true);
        if (!validation.IsValid)
        {
            throw ToValidationException(validation);
        }

        var general = await platformSettingsService.GetGeneralSettingsAsync(ct);
        var vars = BuildSampleVariables(def, normalizedLang, general);
        var renderedSubject = $"[TEST] {engine.RenderSubject(def, subjectTpl, vars)}";
        var renderedHtml = engine.RenderHtml(def, htmlTpl, vars);
        var plainText = engine.ConvertHtmlToPlainText(renderedHtml);

        var activeVersionNumber = sourceMode.Equals("published", StringComparison.OrdinalIgnoreCase)
            ? (await context.EmailTemplates.AsNoTracking().Where(t => t.TemplateKey == def.TemplateKey).Select(t => t.ActiveVersionNumber).FirstOrDefaultAsync(ct))
            : null;

        EmailDeliveryLog log;
        try
        {
            await emailSender.SendEmailAsync(recipientEmail.Trim(), renderedSubject, renderedHtml, plainText);
            log = EmailDeliveryLog.CreateSubmitted(
                def.TemplateKey,
                activeVersionNumber,
                sourceMode.Equals("default", StringComparison.OrdinalIgnoreCase),
                usedFallback: false,
                fallbackReason: null,
                normalizedLang,
                deliveryPurpose: "Test",
                isTest: true,
                recipientEmail.Trim(),
                correlationId: Guid.NewGuid().ToString("N")[..12]);
        }
        catch (Exception ex)
        {
            log = EmailDeliveryLog.CreateFailed(
                def.TemplateKey,
                activeVersionNumber,
                sourceMode.Equals("default", StringComparison.OrdinalIgnoreCase),
                usedFallback: false,
                fallbackReason: null,
                normalizedLang,
                deliveryPurpose: "Test",
                isTest: true,
                recipientEmail.Trim(),
                failureCategory: ClassifyFailure(ex),
                safeFailureSummary: localizer["Email.Delivery.GenericFailure"],
                correlationId: Guid.NewGuid().ToString("N")[..12]);
        }

        cache.Set(rateKey, recentCount + 1, TimeSpan.FromMinutes(10));
        context.EmailDeliveryLogs.Add(log);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Email.TestSent",
            EntityType: "EmailTemplate",
            EntityId: def.TemplateKey,
            ActorUserIdOverride: actorUserId,
            Metadata: new Dictionary<string, object?>
            {
                ["templateKey"] = def.TemplateKey,
                ["language"] = normalizedLang,
                ["sourceMode"] = sourceMode,
                ["status"] = log.Status.ToString()
            },
            Outcome: log.Status == EmailDeliveryStatus.Submitted ? "Success" : "Failed",
            EventKey: HistoryEventKeys.PlatformSettingsUpdated,
            ModuleKey: HistoryModuleKeys.Settings,
            ResourceNameSnapshot: actorDisplayName ?? localizer[def.TitleKey]),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);
        return ToDeliveryLogDto(log, canViewRecipientDetails: true);
    }

    public async Task<EmailDeliveryLogsPageDto> GetDeliveryLogsAsync(
        string? templateKey,
        string? language,
        EmailDeliveryStatus? status,
        bool? isTest,
        bool? usedFallback,
        DateTime? fromUtc,
        DateTime? toUtc,
        string? search,
        int pageNumber,
        int pageSize,
        bool canViewRecipientDetails,
        CancellationToken ct = default)
    {
        pageNumber = Math.Max(1, pageNumber);
        pageSize = Math.Clamp(pageSize, 10, 100);

        var query = context.EmailDeliveryLogs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(templateKey))
        {
            query = query.Where(l => l.TemplateKey == templateKey.Trim());
        }
        if (!string.IsNullOrWhiteSpace(language))
        {
            query = query.Where(l => l.Language == language.Trim().ToLowerInvariant());
        }
        if (status.HasValue)
        {
            query = query.Where(l => l.Status == status.Value);
        }
        if (isTest.HasValue)
        {
            query = query.Where(l => l.IsTest == isTest.Value);
        }
        if (usedFallback.HasValue)
        {
            query = query.Where(l => l.UsedFallback == usedFallback.Value);
        }
        if (fromUtc.HasValue)
        {
            query = query.Where(l => l.CreatedAtUtc >= fromUtc.Value);
        }
        if (toUtc.HasValue)
        {
            query = query.Where(l => l.CreatedAtUtc <= toUtc.Value);
        }
        if (!string.IsNullOrWhiteSpace(search) && canViewRecipientDetails)
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(l =>
                l.RecipientEmail.ToLower().Contains(term) ||
                l.TemplateKey.ToLower().Contains(term) ||
                (l.CorrelationId != null && l.CorrelationId.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(l => l.CreatedAtUtc)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = rows.Select(r => ToDeliveryLogDto(r, canViewRecipientDetails)).ToList();
        return new EmailDeliveryLogsPageDto(items, totalCount, pageNumber, pageSize);
    }

    public async Task<RenderedEmailResult> RenderOperationalEmailAsync(
        string templateKey,
        string language,
        IReadOnlyDictionary<string, string?> runtimeVariables,
        CancellationToken ct = default)
    {
        var def = RequireRegisteredTemplate(templateKey);
        var normalizedLang = string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase) ? "ar" : "en";

        // Validate required runtime variables are present before rendering anything
        foreach (var reqVar in def.Variables.Where(v => v.Required))
        {
            if (!runtimeVariables.TryGetValue(reqVar.Name, out var val) || string.IsNullOrWhiteSpace(val))
            {
                throw new InvalidOperationException(
                    $"Missing required runtime email variable '{reqVar.Name}' for template '{def.TemplateKey}'.");
            }
        }

        var general = await platformSettingsService.GetGeneralSettingsAsync(ct);
        var mergedVars = MergeWithBranding(normalizedLang, general, runtimeVariables);
        var active = await GetCachedActiveTemplateAsync(def, ct);

        if (active.VersionNumber.HasValue)
        {
            var customSubj = normalizedLang == "ar" ? active.SubjectAr : active.SubjectEn;
            var customHtml = normalizedLang == "ar" ? active.HtmlAr : active.HtmlEn;

            try
            {
                var check = engine.ValidateVariant(def, normalizedLang, customSubj, customHtml, requireComplete: true);
                if (active.ContractVersion == def.ContractVersion && check.IsValid && !string.IsNullOrWhiteSpace(customHtml))
                {
                    var subject = engine.RenderSubject(def, customSubj!, mergedVars);
                    var html = engine.RenderHtml(def, customHtml, mergedVars);
                    var plain = engine.ConvertHtmlToPlainText(html);
                    return new RenderedEmailResult(
                        def.TemplateKey,
                        active.VersionNumber,
                        IsDefaultTemplate: false,
                        UsedFallback: false,
                        FallbackReason: null,
                        normalizedLang,
                        subject,
                        html,
                        plain);
                }

                return RenderBundledFallback(
                    def,
                    normalizedLang,
                    mergedVars,
                    failedVersionNumber: active.VersionNumber,
                    fallbackReason: active.ContractVersion != def.ContractVersion
                        ? "TemplateContractMismatch"
                        : "CustomTemplateValidationFailed");
            }
            catch (Exception)
            {
                return RenderBundledFallback(
                    def,
                    normalizedLang,
                    mergedVars,
                    failedVersionNumber: active.VersionNumber,
                    fallbackReason: "CustomTemplateRenderException");
            }
        }

        var defSubjectTpl = normalizedLang == "ar" ? def.DefaultSubjectAr : def.DefaultSubjectEn;
        var defHtmlTpl = normalizedLang == "ar" ? def.DefaultHtmlAr : def.DefaultHtmlEn;
        var renderedDefSubj = engine.RenderSubject(def, defSubjectTpl, mergedVars);
        var renderedDefHtml = engine.RenderHtml(def, defHtmlTpl, mergedVars);
        var renderedDefPlain = engine.ConvertHtmlToPlainText(renderedDefHtml);

        return new RenderedEmailResult(
            def.TemplateKey,
            EffectiveVersionNumber: null,
            IsDefaultTemplate: true,
            UsedFallback: false,
            FallbackReason: null,
            normalizedLang,
            renderedDefSubj,
            renderedDefHtml,
            renderedDefPlain);
    }

    public async Task RecordDeliveryAsync(
        RenderedEmailResult rendered,
        string recipientEmail,
        string deliveryPurpose,
        bool isTest,
        bool succeeded,
        string? failureCategory,
        string? safeFailureSummary,
        string? correlationId,
        CancellationToken ct = default)
    {
        var log = succeeded
            ? EmailDeliveryLog.CreateSubmitted(
                rendered.TemplateKey,
                rendered.EffectiveVersionNumber,
                rendered.IsDefaultTemplate,
                rendered.UsedFallback,
                rendered.FallbackReason,
                rendered.Language,
                deliveryPurpose,
                isTest,
                recipientEmail,
                correlationId)
            : EmailDeliveryLog.CreateFailed(
                rendered.TemplateKey,
                rendered.EffectiveVersionNumber,
                rendered.IsDefaultTemplate,
                rendered.UsedFallback,
                rendered.FallbackReason,
                rendered.Language,
                deliveryPurpose,
                isTest,
                recipientEmail,
                failureCategory ?? "DeliveryError",
                safeFailureSummary ?? "Failed to submit email.",
                correlationId);

        context.EmailDeliveryLogs.Add(log);
        await context.SaveChangesAsync(ct);
    }

    private async Task TryRecordDeliveryBestEffortAsync(
        RenderedEmailResult rendered,
        string recipientEmail,
        string deliveryPurpose,
        bool isTest,
        bool succeeded,
        string? failureCategory,
        string? safeFailureSummary,
        string? correlationId,
        CancellationToken ct)
    {
        try
        {
            await RecordDeliveryAsync(
                rendered,
                recipientEmail,
                deliveryPurpose,
                isTest,
                succeeded,
                failureCategory,
                safeFailureSummary,
                correlationId,
                ct);
        }
        catch (Exception logEx)
        {
            logger.LogWarning(
                logEx,
                "Failed to persist email delivery log after submission outcome {Succeeded} for template {TemplateKey} (purpose {DeliveryPurpose}, correlation {CorrelationId}).",
                succeeded,
                rendered.TemplateKey,
                deliveryPurpose,
                correlationId);
        }
    }

    public async Task SendTemplatedEmailAsync(
        string templateKey,
        string recipientEmail,
        string language,
        IReadOnlyDictionary<string, string?> runtimeVariables,
        string deliveryPurpose,
        string? correlationId = null,
        CancellationToken ct = default)
    {
        var rendered = await RenderOperationalEmailAsync(templateKey, language, runtimeVariables, ct);
        try
        {
            await emailSender.SendEmailAsync(recipientEmail, rendered.Subject, rendered.HtmlBody, rendered.PlainTextBody);
        }
        catch (Exception ex)
        {
            await TryRecordDeliveryBestEffortAsync(
                rendered,
                recipientEmail,
                deliveryPurpose,
                isTest: false,
                succeeded: false,
                failureCategory: ClassifyFailure(ex),
                safeFailureSummary: localizer["Email.Delivery.GenericFailure"],
                correlationId: correlationId,
                ct: ct);
            throw;
        }

        await TryRecordDeliveryBestEffortAsync(
            rendered,
            recipientEmail,
            deliveryPurpose,
            isTest: false,
            succeeded: true,
            failureCategory: null,
            safeFailureSummary: null,
            correlationId: correlationId,
            ct: ct);
    }

    private RenderedEmailResult RenderBundledFallback(
        EmailTemplateDefinition def,
        string normalizedLang,
        IReadOnlyDictionary<string, string?> mergedVars,
        int? failedVersionNumber,
        string fallbackReason)
    {
        var subjTpl = normalizedLang == "ar" ? def.DefaultSubjectAr : def.DefaultSubjectEn;
        var htmlTpl = normalizedLang == "ar" ? def.DefaultHtmlAr : def.DefaultHtmlEn;
        var subj = engine.RenderSubject(def, subjTpl, mergedVars);
        var html = engine.RenderHtml(def, htmlTpl, mergedVars);
        var plain = engine.ConvertHtmlToPlainText(html);

        return new RenderedEmailResult(
            def.TemplateKey,
            EffectiveVersionNumber: failedVersionNumber,
            IsDefaultTemplate: true,
            UsedFallback: true,
            FallbackReason: fallbackReason,
            normalizedLang,
            subj,
            html,
            plain);
    }

    private async Task<CachedActiveTemplate> GetCachedActiveTemplateAsync(
        EmailTemplateDefinition def,
        CancellationToken ct)
    {
        var dbVersionNumber = await context.EmailTemplates
            .AsNoTracking()
            .Where(t => t.TemplateKey == def.TemplateKey)
            .Select(t => t.ActiveVersionNumber)
            .FirstOrDefaultAsync(ct);

        if (cache.TryGetValue(CacheKey(def.TemplateKey), out CachedActiveTemplate? cached) &&
            cached is not null &&
            cached.VersionNumber == dbVersionNumber)
        {
            return cached;
        }

        CachedActiveTemplate loaded;
        if (dbVersionNumber.HasValue)
        {
            var version = await context.EmailTemplateVersions
                .AsNoTracking()
                .Where(v => v.TemplateKey == def.TemplateKey && v.VersionNumber == dbVersionNumber.Value)
                .Select(v => new
                {
                    v.VersionNumber,
                    v.ContractVersion,
                    v.SubjectEn,
                    v.HtmlEn,
                    v.SubjectAr,
                    v.HtmlAr
                })
                .FirstOrDefaultAsync(ct);

            loaded = version is not null
                ? new CachedActiveTemplate(
                    version.VersionNumber,
                    version.ContractVersion,
                    version.SubjectEn,
                    version.HtmlEn,
                    version.SubjectAr,
                    version.HtmlAr)
                : new CachedActiveTemplate(null, def.ContractVersion, null, null, null, null);
        }
        else
        {
            loaded = new CachedActiveTemplate(null, def.ContractVersion, null, null, null, null);
        }

        cache.Set(CacheKey(def.TemplateKey), loaded, TemplateCacheTtl);
        return loaded;
    }

    private async Task<(string Subject, string Html)> ResolveSourceContentAsync(
        EmailTemplateDefinition def,
        string lang,
        string sourceMode,
        string? draftSubject,
        string? draftHtml,
        CancellationToken ct)
    {
        if (sourceMode.Equals("draft", StringComparison.OrdinalIgnoreCase))
        {
            if (draftSubject is not null || draftHtml is not null)
            {
                return (draftSubject ?? string.Empty, draftHtml ?? string.Empty);
            }

            var entity = await context.EmailTemplates
                .AsNoTracking()
                .Include(t => t.Draft)
                .FirstOrDefaultAsync(t => t.TemplateKey == def.TemplateKey, ct);

            if (entity?.Draft is not null)
            {
                return lang == "ar"
                    ? (entity.Draft.SubjectAr ?? string.Empty, entity.Draft.HtmlAr ?? string.Empty)
                    : (entity.Draft.SubjectEn ?? string.Empty, entity.Draft.HtmlEn ?? string.Empty);
            }
        }
        else if (sourceMode.Equals("published", StringComparison.OrdinalIgnoreCase))
        {
            var active = await GetCachedActiveTemplateAsync(def, ct);
            if (active.VersionNumber.HasValue)
            {
                return lang == "ar"
                    ? (active.SubjectAr ?? def.DefaultSubjectAr, active.HtmlAr ?? def.DefaultHtmlAr)
                    : (active.SubjectEn ?? def.DefaultSubjectEn, active.HtmlEn ?? def.DefaultHtmlEn);
            }
        }

        return lang == "ar"
            ? (def.DefaultSubjectAr, def.DefaultHtmlAr)
            : (def.DefaultSubjectEn, def.DefaultHtmlEn);
    }

    private Dictionary<string, string?> BuildSampleVariables(
        EmailTemplateDefinition def,
        string language,
        GeneralPlatformSettings? general)
    {
        var dict = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var isAr = language == "ar";
        foreach (var v in def.Variables)
        {
            dict[v.Name] = isAr ? v.SampleValueAr : v.SampleValueEn;
        }

        if (general is not null)
        {
            return MergeWithBranding(language, general, dict);
        }

        return dict;
    }

    private Dictionary<string, string?> MergeWithBranding(
        string language,
        GeneralPlatformSettings general,
        IReadOnlyDictionary<string, string?> runtimeVariables)
    {
        var result = new Dictionary<string, string?>(runtimeVariables, StringComparer.OrdinalIgnoreCase);

        if (!result.TryGetValue("PlatformName", out var platformName) || string.IsNullOrWhiteSpace(platformName))
        {
            result["PlatformName"] = general.GetPlatformName(language);
        }
        if (!result.TryGetValue("CopyrightText", out var copyrightText) || string.IsNullOrWhiteSpace(copyrightText))
        {
            result["CopyrightText"] = general.GetCopyrightText(language);
        }
        if (!result.TryGetValue("SupportEmail", out var supportEmail) || string.IsNullOrWhiteSpace(supportEmail))
        {
            result["SupportEmail"] = general.SupportEmail ?? string.Empty;
        }
        if (!result.TryGetValue("OfficialWebsite", out var officialWebsite) || string.IsNullOrWhiteSpace(officialWebsite))
        {
            result["OfficialWebsite"] = general.OfficialWebsite ?? string.Empty;
        }
        if (!result.TryGetValue("PlatformLogoUrl", out var platformLogoUrl) || string.IsNullOrWhiteSpace(platformLogoUrl))
        {
            var origin = configuration["Dashboard:Origin"]?.TrimEnd('/');
            var logo = general.LightLogoUrl;
            result["PlatformLogoUrl"] = !string.IsNullOrWhiteSpace(logo) && !string.IsNullOrWhiteSpace(origin)
                ? $"{origin}{logo}"
                : logo ?? (!string.IsNullOrWhiteSpace(origin) ? $"{origin}/logo-dark.png" : "/logo-dark.png");
        }

        return result;
    }

    private EmailTemplateDefinition RequireRegisteredTemplate(string templateKey)
    {
        return EmailTemplateRegistry.Find(templateKey)
            ?? throw AppException.NotFound(localizer["Email.Template.NotFound"]);
    }

    private static AppException ToValidationException(EmailTemplateValidationResultDto validation)
    {
        var dict = validation.Errors
            .GroupBy(e => $"{e.Language}.{e.Field}")
            .ToDictionary(g => g.Key, g => g.Select(e => e.Message).ToArray());
        return new AppException(dict, "EMAIL_TEMPLATE_VALIDATION_FAILED");
    }

    private EmailDeliveryLogItemDto ToDeliveryLogDto(EmailDeliveryLog log, bool canViewRecipientDetails)
    {
        var def = EmailTemplateRegistry.Find(log.TemplateKey);
        var title = def is not null ? localizer[def.TitleKey].Value : log.TemplateKey;
        var recipientDisplay = canViewRecipientDetails ? log.RecipientEmail : MaskEmail(log.RecipientEmail) ?? "***";

        return new EmailDeliveryLogItemDto(
            log.Id,
            log.TemplateKey,
            title,
            log.EffectiveVersionNumber,
            log.IsDefaultTemplate,
            log.UsedFallback,
            log.FallbackReason,
            log.Language,
            log.DeliveryPurpose,
            log.IsTest,
            recipientDisplay,
            !canViewRecipientDetails,
            log.Status,
            log.AttemptCount,
            log.FailureCategory,
            log.SafeFailureSummary,
            log.CorrelationId,
            log.CreatedAtUtc,
            log.SubmittedAtUtc);
    }

    private static string ClassifyFailure(Exception ex) => ex switch
    {
        AuthenticationException => "AuthenticationFailed",
        TimeoutException => "Timeout",
        _ => "TransportError"
    };

    private static string? MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return null;
        var at = email.IndexOf('@', StringComparison.Ordinal);
        if (at <= 1) return "***";
        var local = email[..at];
        var domain = email[(at + 1)..];
        var prefix = local.Length >= 2 ? local[..2] : local[..1];
        return $"{prefix}***@{domain}";
    }
}
