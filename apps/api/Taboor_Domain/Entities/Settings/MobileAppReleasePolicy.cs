namespace Taboor_Domain.Entities.Settings;

public enum MobilePlatform
{
    Android = 1,
    Ios = 2
}

public enum MobileUpdatePolicyType
{
    Silent = 1,
    Optional = 2,
    Mandatory = 3
}

public enum MobileReleasePolicyStatus
{
    Draft = 1,
    Scheduled = 2,
    Active = 3,
    Superseded = 4,
    Canceled = 5
}

public class MobileAppReleasePolicy
{
    public Guid Id { get; private set; }
    public MobilePlatform Platform { get; private set; }
    public string LatestVersion { get; private set; } = null!;
    public string MinimumSupportedVersion { get; private set; } = null!;
    public int? BuildNumber { get; private set; }
    public MobileUpdatePolicyType UpdatePolicy { get; private set; }
    public string StoreUrl { get; private set; } = null!;
    public string ReleaseNotesEn { get; private set; } = string.Empty;
    public string ReleaseNotesAr { get; private set; } = string.Empty;
    public string UpdateMessageEn { get; private set; } = string.Empty;
    public string UpdateMessageAr { get; private set; } = string.Empty;
    public MobileReleasePolicyStatus Status { get; private set; } = MobileReleasePolicyStatus.Draft;
    public DateTime? ScheduledAtUtc { get; private set; }
    public DateTime? ActivatedAtUtc { get; private set; }
    public DateTime? CanceledAtUtc { get; private set; }
    public bool StoreAvailabilityConfirmed { get; private set; }
    public string? StoreConfirmedByUserId { get; private set; }
    public string? StoreConfirmedByDisplayName { get; private set; }
    public DateTime? StoreConfirmedAtUtc { get; private set; }
    public string? CreatedByUserId { get; private set; }
    public string? CreatedByDisplayName { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public string ConcurrencyStamp { get; private set; } = Guid.NewGuid().ToString("N");

    private MobileAppReleasePolicy() { }

    public static MobileAppReleasePolicy Create(
        MobilePlatform platform,
        string latestVersion,
        string minimumSupportedVersion,
        int? buildNumber,
        MobileUpdatePolicyType updatePolicy,
        string storeUrl,
        string? releaseNotesEn,
        string? releaseNotesAr,
        string? updateMessageEn,
        string? updateMessageAr,
        bool storeAvailabilityConfirmed,
        string? actorUserId,
        string? actorDisplayName)
    {
        var now = DateTime.UtcNow;
        return new MobileAppReleasePolicy
        {
            Id = Guid.NewGuid(),
            Platform = platform,
            LatestVersion = latestVersion.Trim(),
            MinimumSupportedVersion = minimumSupportedVersion.Trim(),
            BuildNumber = buildNumber,
            UpdatePolicy = updatePolicy,
            StoreUrl = storeUrl.Trim(),
            ReleaseNotesEn = releaseNotesEn?.Trim() ?? string.Empty,
            ReleaseNotesAr = releaseNotesAr?.Trim() ?? string.Empty,
            UpdateMessageEn = updateMessageEn?.Trim() ?? string.Empty,
            UpdateMessageAr = updateMessageAr?.Trim() ?? string.Empty,
            Status = MobileReleasePolicyStatus.Draft,
            StoreAvailabilityConfirmed = storeAvailabilityConfirmed,
            StoreConfirmedByUserId = storeAvailabilityConfirmed ? actorUserId : null,
            StoreConfirmedByDisplayName = storeAvailabilityConfirmed ? actorDisplayName : null,
            StoreConfirmedAtUtc = storeAvailabilityConfirmed ? now : null,
            CreatedByUserId = actorUserId,
            CreatedByDisplayName = actorDisplayName,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void Activate(DateTime utcNow, string? actorUserId, string? actorDisplayName)
    {
        Status = MobileReleasePolicyStatus.Active;
        ActivatedAtUtc = utcNow;
        if (!StoreAvailabilityConfirmed)
        {
            StoreAvailabilityConfirmed = true;
            StoreConfirmedByUserId = actorUserId;
            StoreConfirmedByDisplayName = actorDisplayName;
            StoreConfirmedAtUtc = utcNow;
        }
        UpdatedAtUtc = utcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Schedule(DateTime scheduledAtUtc, string? actorUserId, string? actorDisplayName)
    {
        Status = MobileReleasePolicyStatus.Scheduled;
        ScheduledAtUtc = scheduledAtUtc;
        if (!StoreAvailabilityConfirmed)
        {
            StoreAvailabilityConfirmed = true;
            StoreConfirmedByUserId = actorUserId;
            StoreConfirmedByDisplayName = actorDisplayName;
            StoreConfirmedAtUtc = DateTime.UtcNow;
        }
        UpdatedAtUtc = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Supersede(DateTime utcNow)
    {
        if (Status == MobileReleasePolicyStatus.Active)
        {
            Status = MobileReleasePolicyStatus.Superseded;
            UpdatedAtUtc = utcNow;
            ConcurrencyStamp = Guid.NewGuid().ToString("N");
        }
    }

    public void Cancel(DateTime utcNow)
    {
        Status = MobileReleasePolicyStatus.Canceled;
        CanceledAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }
}
