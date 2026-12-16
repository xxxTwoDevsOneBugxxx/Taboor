using Taboor_Domain.Entities.Settings;

namespace Taboor_Application.Features.Settings.Email;

public enum EmailTemplateCategory
{
    AccountAndAuth = 1,
    InvitationsAndBusiness = 2,
    Support = 3,
    Security = 4
}

public enum EmailVariableType
{
    Text = 1,
    Integer = 2,
    Decimal = 3,
    Date = 4,
    DateTime = 5,
    Email = 6,
    TrustedUrl = 7,
    BrandingAssetUrl = 8,
    SensitiveText = 9,
    SensitiveUrl = 10
}

public enum EmailValidationSeverity
{
    Error = 1,
    Warning = 2
}

public sealed record EmailVariableDefinition(
    string Name,
    EmailVariableType Type,
    bool Required,
    bool IsSensitive,
    string DescriptionKey,
    string SampleValueEn,
    string SampleValueAr);

public sealed record EmailTemplateDefinition(
    string TemplateKey,
    EmailTemplateCategory Category,
    int ContractVersion,
    bool IsSecurityCritical,
    bool SupportsCustomization,
    string TitleKey,
    string DescriptionKey,
    string TriggerOperation,
    IReadOnlyList<EmailVariableDefinition> Variables,
    string DefaultSubjectEn,
    string DefaultHtmlEn,
    string DefaultSubjectAr,
    string DefaultHtmlAr);

public sealed record EmailServiceStatusDto(
    bool IsConfigured,
    string ProviderName,
    string Host,
    int Port,
    string SecurityMode,
    bool CredentialsConfigured,
    string? MaskedUsername,
    string EffectiveSenderNameEn,
    string EffectiveSenderNameAr,
    string EffectiveSenderEmail,
    string? ReplyToEmail,
    bool SenderDiffersFromSmtpMailbox,
    string EffectiveStatus,
    DateTime? LastSuccessfulSubmissionUtc,
    DateTime? LastFailedSubmissionUtc,
    int RegisteredTemplatesCount,
    int CustomPublishedTemplatesCount,
    int DraftTemplatesCount);

public sealed record EmailTemplateCatalogItemDto(
    string TemplateKey,
    EmailTemplateCategory Category,
    string Title,
    string Description,
    string TriggerOperation,
    int ContractVersion,
    bool IsSecurityCritical,
    bool SupportsCustomization,
    string EffectiveStatus,
    int? ActiveVersionNumber,
    bool HasDraft,
    bool HasContractWarning,
    DateTime? LastUpdatedAtUtc,
    string? LastUpdatedByDisplayName,
    DateTime? LastPublishedAtUtc,
    string? LastPublishedByDisplayName);

public sealed record EmailValidationIssueDto(
    EmailValidationSeverity Severity,
    string Code,
    string Message,
    string Language,
    string Field,
    int? LineNumber = null,
    int? ColumnNumber = null,
    string? SuggestedFix = null);

public sealed record EmailTemplateValidationResultDto(
    bool IsValid,
    IReadOnlyList<EmailValidationIssueDto> Errors,
    IReadOnlyList<EmailValidationIssueDto> Warnings);

public sealed record EmailTemplateDraftDto(
    string? SubjectEn,
    string? HtmlEn,
    string? VisualBlocksEnJson,
    string? SubjectAr,
    string? HtmlAr,
    string? VisualBlocksArJson,
    int ContractVersion,
    DateTime UpdatedAtUtc,
    string? UpdatedByDisplayName,
    string ConcurrencyStamp);

public sealed record EmailTemplatePublishedDto(
    Guid VersionId,
    int VersionNumber,
    int ContractVersion,
    string SubjectEn,
    string HtmlEn,
    string? VisualBlocksEnJson,
    string SubjectAr,
    string HtmlAr,
    string? VisualBlocksArJson,
    string? PublicationNote,
    DateTime PublishedAtUtc,
    string? PublishedByDisplayName);

public sealed record EmailVariableContractDto(
    string Name,
    EmailVariableType Type,
    bool Required,
    bool IsSensitive,
    string Description,
    string SampleValue);

public sealed record EmailTemplateDetailDto(
    string TemplateKey,
    EmailTemplateCategory Category,
    string Title,
    string Description,
    string TriggerOperation,
    int ContractVersion,
    bool IsSecurityCritical,
    bool SupportsCustomization,
    string EffectiveStatus,
    string DefaultSubjectEn,
    string DefaultHtmlEn,
    string DefaultSubjectAr,
    string DefaultHtmlAr,
    EmailTemplateDraftDto? Draft,
    EmailTemplatePublishedDto? Published,
    IReadOnlyList<EmailVariableContractDto> Variables,
    EmailTemplateValidationResultDto? DraftValidation);

public sealed record EmailTemplateVersionSummaryDto(
    Guid Id,
    int VersionNumber,
    int ContractVersion,
    bool IsActive,
    string SubjectEn,
    string SubjectAr,
    string? PublicationNote,
    DateTime PublishedAtUtc,
    string? PublishedByDisplayName);

public sealed record EmailTemplateVersionDetailDto(
    Guid Id,
    string TemplateKey,
    int VersionNumber,
    int ContractVersion,
    bool IsActive,
    string SubjectEn,
    string HtmlEn,
    string? VisualBlocksEnJson,
    string SubjectAr,
    string HtmlAr,
    string? VisualBlocksArJson,
    string? PublicationNote,
    DateTime PublishedAtUtc,
    string? PublishedByDisplayName);

public sealed record EmailTemplatePreviewDto(
    string TemplateKey,
    string Language,
    string SourceMode,
    string Subject,
    string SanitizedHtml,
    string PlainText,
    EmailTemplateValidationResultDto Validation);

public sealed record EmailConnectionTestResultDto(
    bool Success,
    string Status,
    string Message,
    string Host,
    int Port,
    string SecurityMode,
    DateTime TestedAtUtc,
    long DurationMs);

public sealed record EmailDeliveryLogItemDto(
    Guid Id,
    string TemplateKey,
    string TemplateTitle,
    int? EffectiveVersionNumber,
    bool IsDefaultTemplate,
    bool UsedFallback,
    string? FallbackReason,
    string Language,
    string DeliveryPurpose,
    bool IsTest,
    string RecipientDisplay,
    bool RecipientMasked,
    EmailDeliveryStatus Status,
    int AttemptCount,
    string? FailureCategory,
    string? SafeFailureSummary,
    string? CorrelationId,
    DateTime CreatedAtUtc,
    DateTime? SubmittedAtUtc);

public sealed record EmailDeliveryLogsPageDto(
    IReadOnlyList<EmailDeliveryLogItemDto> Items,
    int TotalCount,
    int PageNumber,
    int PageSize);
