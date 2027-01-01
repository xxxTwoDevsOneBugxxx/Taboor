namespace Taboor_Domain.Entities.Settings;

public enum EmailDeliveryStatus
{
    Submitted = 1,
    Failed = 2
}

/// <summary>
/// Tracks customizable email template lifecycle metadata and active published version pointer.
/// Bundled default templates live in the code-defined EmailTemplateRegistry.
/// </summary>
public class EmailTemplate
{
    public Guid Id { get; private set; }
    public string TemplateKey { get; private set; } = null!;
    public Guid? ActiveVersionId { get; private set; }
    public int? ActiveVersionNumber { get; private set; }
    public int ContractVersion { get; private set; } = 1;
    public string ConcurrencyStamp { get; private set; } = null!;
    public DateTime UpdatedAtUtc { get; private set; }
    public string? UpdatedByUserId { get; private set; }
    public string? UpdatedByDisplayName { get; private set; }

    public EmailTemplateDraft? Draft { get; private set; }
    public ICollection<EmailTemplateVersion> Versions { get; private set; } = [];

    private EmailTemplate() { }

    public static EmailTemplate Create(
        string templateKey,
        int contractVersion,
        string? actorUserId,
        string? actorDisplayName)
    {
        return new EmailTemplate
        {
            Id = Guid.NewGuid(),
            TemplateKey = templateKey.Trim(),
            ContractVersion = contractVersion,
            ConcurrencyStamp = Guid.NewGuid().ToString("N"),
            UpdatedAtUtc = DateTime.UtcNow,
            UpdatedByUserId = actorUserId,
            UpdatedByDisplayName = actorDisplayName
        };
    }

    public void SetActiveVersion(
        EmailTemplateVersion version,
        string? actorUserId,
        string? actorDisplayName)
    {
        ActiveVersionId = version.Id;
        ActiveVersionNumber = version.VersionNumber;
        ContractVersion = version.ContractVersion;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
        UpdatedAtUtc = DateTime.UtcNow;
        UpdatedByUserId = actorUserId;
        UpdatedByDisplayName = actorDisplayName;
    }

    public void ClearActiveVersion(
        int contractVersion,
        string? actorUserId,
        string? actorDisplayName)
    {
        ActiveVersionId = null;
        ActiveVersionNumber = null;
        ContractVersion = contractVersion;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
        UpdatedAtUtc = DateTime.UtcNow;
        UpdatedByUserId = actorUserId;
        UpdatedByDisplayName = actorDisplayName;
    }

    public void Touch(string? actorUserId, string? actorDisplayName)
    {
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
        UpdatedAtUtc = DateTime.UtcNow;
        UpdatedByUserId = actorUserId;
        UpdatedByDisplayName = actorDisplayName;
    }
}

/// <summary>
/// Editable bilingual draft for a registered email template.
/// Draft changes never affect production email rendering until explicitly published.
/// </summary>
public class EmailTemplateDraft
{
    public Guid Id { get; private set; }
    public Guid EmailTemplateId { get; private set; }
    public string TemplateKey { get; private set; } = null!;
    public int ContractVersion { get; private set; } = 1;
    public string? SubjectEn { get; private set; }
    public string? HtmlEn { get; private set; }
    public string? VisualBlocksEnJson { get; private set; }
    public string? SubjectAr { get; private set; }
    public string? HtmlAr { get; private set; }
    public string? VisualBlocksArJson { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public string? UpdatedByUserId { get; private set; }
    public string? UpdatedByDisplayName { get; private set; }
    public string ConcurrencyStamp { get; private set; } = null!;

    public EmailTemplate EmailTemplate { get; private set; } = null!;

    private EmailTemplateDraft() { }

    public static EmailTemplateDraft Create(
        Guid emailTemplateId,
        string templateKey,
        int contractVersion,
        string? subjectEn,
        string? htmlEn,
        string? visualBlocksEnJson,
        string? subjectAr,
        string? htmlAr,
        string? visualBlocksArJson,
        string? actorUserId,
        string? actorDisplayName)
    {
        return new EmailTemplateDraft
        {
            Id = Guid.NewGuid(),
            EmailTemplateId = emailTemplateId,
            TemplateKey = templateKey.Trim(),
            ContractVersion = contractVersion,
            SubjectEn = subjectEn?.Trim(),
            HtmlEn = htmlEn,
            VisualBlocksEnJson = visualBlocksEnJson,
            SubjectAr = subjectAr?.Trim(),
            HtmlAr = htmlAr,
            VisualBlocksArJson = visualBlocksArJson,
            UpdatedAtUtc = DateTime.UtcNow,
            UpdatedByUserId = actorUserId,
            UpdatedByDisplayName = actorDisplayName,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void Update(
        int contractVersion,
        string? subjectEn,
        string? htmlEn,
        string? visualBlocksEnJson,
        string? subjectAr,
        string? htmlAr,
        string? visualBlocksArJson,
        string? actorUserId,
        string? actorDisplayName)
    {
        ContractVersion = contractVersion;
        SubjectEn = subjectEn?.Trim();
        HtmlEn = htmlEn;
        VisualBlocksEnJson = visualBlocksEnJson;
        SubjectAr = subjectAr?.Trim();
        HtmlAr = htmlAr;
        VisualBlocksArJson = visualBlocksArJson;
        UpdatedAtUtc = DateTime.UtcNow;
        UpdatedByUserId = actorUserId;
        UpdatedByDisplayName = actorDisplayName;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }
}

/// <summary>
/// Immutable published snapshot of an email template.
/// </summary>
public class EmailTemplateVersion
{
    public Guid Id { get; private set; }
    public Guid EmailTemplateId { get; private set; }
    public string TemplateKey { get; private set; } = null!;
    public int VersionNumber { get; private set; }
    public int ContractVersion { get; private set; }
    public string SubjectEn { get; private set; } = null!;
    public string HtmlEn { get; private set; } = null!;
    public string? VisualBlocksEnJson { get; private set; }
    public string SubjectAr { get; private set; } = null!;
    public string HtmlAr { get; private set; } = null!;
    public string? VisualBlocksArJson { get; private set; }
    public string? PublicationNote { get; private set; }
    public DateTime PublishedAtUtc { get; private set; }
    public string? PublishedByUserId { get; private set; }
    public string? PublishedByDisplayName { get; private set; }

    public EmailTemplate EmailTemplate { get; private set; } = null!;

    private EmailTemplateVersion() { }

    public static EmailTemplateVersion Create(
        Guid emailTemplateId,
        string templateKey,
        int versionNumber,
        int contractVersion,
        string subjectEn,
        string htmlEn,
        string? visualBlocksEnJson,
        string subjectAr,
        string htmlAr,
        string? visualBlocksArJson,
        string? publicationNote,
        string? publisherUserId,
        string? publisherDisplayName)
    {
        return new EmailTemplateVersion
        {
            Id = Guid.NewGuid(),
            EmailTemplateId = emailTemplateId,
            TemplateKey = templateKey.Trim(),
            VersionNumber = versionNumber,
            ContractVersion = contractVersion,
            SubjectEn = subjectEn.Trim(),
            HtmlEn = htmlEn,
            VisualBlocksEnJson = visualBlocksEnJson,
            SubjectAr = subjectAr.Trim(),
            HtmlAr = htmlAr,
            VisualBlocksArJson = visualBlocksArJson,
            PublicationNote = string.IsNullOrWhiteSpace(publicationNote) ? null : publicationNote.Trim(),
            PublishedAtUtc = DateTime.UtcNow,
            PublishedByUserId = publisherUserId,
            PublishedByDisplayName = publisherDisplayName
        };
    }
}

/// <summary>
/// Safe email submission log record. Never stores OTPs, tokens, reset links, or raw HTML bodies.
/// </summary>
public class EmailDeliveryLog
{
    public Guid Id { get; private set; }
    public string TemplateKey { get; private set; } = null!;
    public int? EffectiveVersionNumber { get; private set; }
    public bool IsDefaultTemplate { get; private set; }
    public bool UsedFallback { get; private set; }
    public string? FallbackReason { get; private set; }
    public string Language { get; private set; } = null!;
    public string DeliveryPurpose { get; private set; } = null!;
    public bool IsTest { get; private set; }
    public string RecipientEmail { get; private set; } = null!;
    public EmailDeliveryStatus Status { get; private set; }
    public int AttemptCount { get; private set; }
    public string? FailureCategory { get; private set; }
    public string? SafeFailureSummary { get; private set; }
    public string? CorrelationId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? SubmittedAtUtc { get; private set; }

    private EmailDeliveryLog() { }

    public static EmailDeliveryLog CreateSubmitted(
        string templateKey,
        int? effectiveVersionNumber,
        bool isDefaultTemplate,
        bool usedFallback,
        string? fallbackReason,
        string language,
        string deliveryPurpose,
        bool isTest,
        string recipientEmail,
        string? correlationId)
    {
        var now = DateTime.UtcNow;
        return new EmailDeliveryLog
        {
            Id = Guid.NewGuid(),
            TemplateKey = templateKey,
            EffectiveVersionNumber = effectiveVersionNumber,
            IsDefaultTemplate = isDefaultTemplate,
            UsedFallback = usedFallback,
            FallbackReason = Truncate(fallbackReason, 200),
            Language = Truncate(language, 10) ?? "en",
            DeliveryPurpose = Truncate(deliveryPurpose, 50) ?? "Transactional",
            IsTest = isTest,
            RecipientEmail = Truncate(recipientEmail.Trim(), 256) ?? string.Empty,
            Status = EmailDeliveryStatus.Submitted,
            AttemptCount = 1,
            CorrelationId = Truncate(correlationId, 64),
            CreatedAtUtc = now,
            SubmittedAtUtc = now
        };
    }

    public static EmailDeliveryLog CreateFailed(
        string templateKey,
        int? effectiveVersionNumber,
        bool isDefaultTemplate,
        bool usedFallback,
        string? fallbackReason,
        string language,
        string deliveryPurpose,
        bool isTest,
        string recipientEmail,
        string failureCategory,
        string safeFailureSummary,
        string? correlationId)
    {
        return new EmailDeliveryLog
        {
            Id = Guid.NewGuid(),
            TemplateKey = templateKey,
            EffectiveVersionNumber = effectiveVersionNumber,
            IsDefaultTemplate = isDefaultTemplate,
            UsedFallback = usedFallback,
            FallbackReason = Truncate(fallbackReason, 200),
            Language = Truncate(language, 10) ?? "en",
            DeliveryPurpose = Truncate(deliveryPurpose, 50) ?? "Transactional",
            IsTest = isTest,
            RecipientEmail = Truncate(recipientEmail.Trim(), 256) ?? string.Empty,
            Status = EmailDeliveryStatus.Failed,
            AttemptCount = 1,
            FailureCategory = Truncate(failureCategory, 100),
            SafeFailureSummary = Truncate(safeFailureSummary, 300),
            CorrelationId = Truncate(correlationId, 64),
            CreatedAtUtc = DateTime.UtcNow,
            SubmittedAtUtc = null
        };
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
