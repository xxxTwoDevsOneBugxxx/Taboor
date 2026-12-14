namespace Taboor_Domain.Entities.Settings;

public enum LegalDocumentCategory
{
    TermsOfService = 1,
    PrivacyPolicy = 2,
    CookiePolicy = 3,
    RefundPolicy = 4,
    BusinessAgreement = 5
}

public enum LegalRevisionType
{
    Minor = 1,
    Major = 2
}

public class LegalDocument
{
    public Guid Id { get; private set; }
    public LegalDocumentCategory Category { get; private set; }
    public Guid? ActiveVersionId { get; private set; }
    public int? ActiveVersionNumber { get; private set; }
    public string? DraftTitleEn { get; private set; }
    public string? DraftTitleAr { get; private set; }
    public string? DraftHtmlEn { get; private set; }
    public string? DraftHtmlAr { get; private set; }
    public LegalRevisionType DraftRevisionType { get; private set; } = LegalRevisionType.Minor;
    public DateTime? DraftEffectiveAtUtc { get; private set; }
    public string? DraftSummary { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public string? UpdatedByUserId { get; private set; }
    public string? UpdatedByDisplayName { get; private set; }
    public string ConcurrencyStamp { get; private set; } = Guid.NewGuid().ToString("N");

    public ICollection<LegalDocumentVersion> Versions { get; private set; } = [];

    private LegalDocument() { }

    public static LegalDocument Create(
        LegalDocumentCategory category,
        string? actorUserId,
        string? actorDisplayName)
    {
        return new LegalDocument
        {
            Id = Guid.NewGuid(),
            Category = category,
            DraftRevisionType = LegalRevisionType.Minor,
            UpdatedAtUtc = DateTime.UtcNow,
            UpdatedByUserId = actorUserId,
            UpdatedByDisplayName = actorDisplayName,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void UpdateDraft(
        string titleEn,
        string titleAr,
        string htmlEn,
        string htmlAr,
        LegalRevisionType revisionType,
        DateTime? effectiveAtUtc,
        string? summary,
        string? actorUserId,
        string? actorDisplayName)
    {
        DraftTitleEn = titleEn.Trim();
        DraftTitleAr = titleAr.Trim();
        DraftHtmlEn = htmlEn;
        DraftHtmlAr = htmlAr;
        DraftRevisionType = revisionType;
        DraftEffectiveAtUtc = effectiveAtUtc;
        DraftSummary = string.IsNullOrWhiteSpace(summary) ? null : summary.Trim();
        UpdatedAtUtc = DateTime.UtcNow;
        UpdatedByUserId = actorUserId;
        UpdatedByDisplayName = actorDisplayName;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void SetActiveVersion(LegalDocumentVersion version, string? actorUserId, string? actorDisplayName)
    {
        ActiveVersionId = version.Id;
        ActiveVersionNumber = version.VersionNumber;
        UpdatedAtUtc = DateTime.UtcNow;
        UpdatedByUserId = actorUserId;
        UpdatedByDisplayName = actorDisplayName;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }
}

public class LegalDocumentVersion
{
    public Guid Id { get; private set; }
    public Guid LegalDocumentId { get; private set; }
    public LegalDocumentCategory Category { get; private set; }
    public int VersionNumber { get; private set; }
    public string TitleEn { get; private set; } = null!;
    public string TitleAr { get; private set; } = null!;
    public string HtmlEn { get; private set; } = null!;
    public string HtmlAr { get; private set; } = null!;
    public LegalRevisionType RevisionType { get; private set; }
    public bool RequiresRenewedAcceptance { get; private set; }
    public DateTime EffectiveAtUtc { get; private set; }
    public DateTime PublishedAtUtc { get; private set; }
    public string? PublishedByUserId { get; private set; }
    public string? PublishedByDisplayName { get; private set; }
    public string? Summary { get; private set; }

    public LegalDocument LegalDocument { get; private set; } = null!;

    private LegalDocumentVersion() { }

    public static LegalDocumentVersion Create(
        Guid legalDocumentId,
        LegalDocumentCategory category,
        int versionNumber,
        string titleEn,
        string titleAr,
        string htmlEn,
        string htmlAr,
        LegalRevisionType revisionType,
        DateTime effectiveAtUtc,
        string? summary,
        string? actorUserId,
        string? actorDisplayName)
    {
        return new LegalDocumentVersion
        {
            Id = Guid.NewGuid(),
            LegalDocumentId = legalDocumentId,
            Category = category,
            VersionNumber = versionNumber,
            TitleEn = titleEn.Trim(),
            TitleAr = titleAr.Trim(),
            HtmlEn = htmlEn,
            HtmlAr = htmlAr,
            RevisionType = revisionType,
            RequiresRenewedAcceptance = revisionType == LegalRevisionType.Major,
            EffectiveAtUtc = effectiveAtUtc,
            PublishedAtUtc = DateTime.UtcNow,
            PublishedByUserId = actorUserId,
            PublishedByDisplayName = actorDisplayName,
            Summary = string.IsNullOrWhiteSpace(summary) ? null : summary.Trim()
        };
    }
}

public class LegalDocumentAcceptance
{
    public Guid Id { get; private set; }
    public Guid LegalDocumentId { get; private set; }
    public Guid LegalDocumentVersionId { get; private set; }
    public LegalDocumentCategory Category { get; private set; }
    public int VersionNumber { get; private set; }
    public string UserId { get; private set; } = null!;
    public DateTime AcceptedAtUtc { get; private set; }
    public string? Source { get; private set; }

    private LegalDocumentAcceptance() { }

    public static LegalDocumentAcceptance Create(
        Guid legalDocumentId,
        Guid versionId,
        LegalDocumentCategory category,
        int versionNumber,
        string userId,
        string? source)
    {
        return new LegalDocumentAcceptance
        {
            Id = Guid.NewGuid(),
            LegalDocumentId = legalDocumentId,
            LegalDocumentVersionId = versionId,
            Category = category,
            VersionNumber = versionNumber,
            UserId = userId,
            AcceptedAtUtc = DateTime.UtcNow,
            Source = string.IsNullOrWhiteSpace(source) ? "web" : source.Trim()
        };
    }
}
