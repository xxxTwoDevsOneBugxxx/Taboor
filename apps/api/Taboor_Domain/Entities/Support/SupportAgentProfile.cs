namespace Taboor_Domain.Entities.Support;

public class SupportAgentProfile
{
    public string UserId { get; private set; } = null!;
    public bool IsEligible { get; private set; } = true;
    public int MaxActiveTickets { get; private set; } = 15;
    public SupportPresenceStatus PresenceStatus { get; private set; } = SupportPresenceStatus.Offline;
    public SupportPresenceStatus PreferredPresenceStatus { get; private set; } = SupportPresenceStatus.Available;
    public bool WasAutoAway { get; private set; }
    public DateTime? LastActivityAtUtc { get; private set; }
    public DateTime? LastDisconnectedAtUtc { get; private set; }
    public string? WorkingHoursJson { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }

    private readonly List<SupportAgentCategory> _specializations = [];
    public IReadOnlyCollection<SupportAgentCategory> Specializations => _specializations.AsReadOnly();

    private SupportAgentProfile() { }

    public static SupportAgentProfile Create(
        string userId,
        bool isEligible = true,
        int maxActiveTickets = 15,
        string? workingHoursJson = null)
    {
        return new SupportAgentProfile
        {
            UserId = userId,
            IsEligible = isEligible,
            MaxActiveTickets = Math.Clamp(maxActiveTickets, 1, 200),
            PresenceStatus = SupportPresenceStatus.Offline,
            PreferredPresenceStatus = SupportPresenceStatus.Available,
            WorkingHoursJson = string.IsNullOrWhiteSpace(workingHoursJson) ? null : workingHoursJson.Trim(),
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    public void UpdateConfiguration(bool isEligible, int maxActiveTickets, string? workingHoursJson)
    {
        IsEligible = isEligible;
        MaxActiveTickets = Math.Clamp(maxActiveTickets, 1, 200);
        WorkingHoursJson = string.IsNullOrWhiteSpace(workingHoursJson) ? null : workingHoursJson.Trim();
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void SetPresenceManual(SupportPresenceStatus status, DateTime utcNow)
    {
        PreferredPresenceStatus = status;
        PresenceStatus = status;
        WasAutoAway = false;
        LastActivityAtUtc = utcNow;
        if (status != SupportPresenceStatus.Offline)
        {
            LastDisconnectedAtUtc = null;
        }
        UpdatedAtUtc = utcNow;
    }

    public bool RestoreOnConnect(DateTime utcNow)
    {
        LastDisconnectedAtUtc = null;
        LastActivityAtUtc = utcNow;

        if (PreferredPresenceStatus == SupportPresenceStatus.Offline)
        {
            var changed = PresenceStatus != SupportPresenceStatus.Offline;
            PresenceStatus = SupportPresenceStatus.Offline;
            WasAutoAway = false;
            UpdatedAtUtc = utcNow;
            return changed;
        }

        if (PresenceStatus == SupportPresenceStatus.Offline || (PresenceStatus == SupportPresenceStatus.Away && WasAutoAway))
        {
            PresenceStatus = PreferredPresenceStatus;
            WasAutoAway = false;
            UpdatedAtUtc = utcNow;
            return true;
        }

        return false;
    }

    public void RecordActivity(DateTime utcNow)
    {
        LastActivityAtUtc = utcNow;
        LastDisconnectedAtUtc = null;
        if (PresenceStatus == SupportPresenceStatus.Away && WasAutoAway && PreferredPresenceStatus == SupportPresenceStatus.Available)
        {
            PresenceStatus = SupportPresenceStatus.Available;
            WasAutoAway = false;
            UpdatedAtUtc = utcNow;
        }
        else if (PresenceStatus == SupportPresenceStatus.Offline && PreferredPresenceStatus != SupportPresenceStatus.Offline)
        {
            PresenceStatus = PreferredPresenceStatus;
            WasAutoAway = false;
            UpdatedAtUtc = utcNow;
        }
    }

    public void MarkAutoAway(DateTime utcNow)
    {
        if (PresenceStatus == SupportPresenceStatus.Available)
        {
            PresenceStatus = SupportPresenceStatus.Away;
            WasAutoAway = true;
            UpdatedAtUtc = utcNow;
        }
    }

    public void MarkDisconnected(DateTime utcNow)
    {
        LastDisconnectedAtUtc = utcNow;
        UpdatedAtUtc = utcNow;
    }

    public void MarkOffline(DateTime utcNow)
    {
        PresenceStatus = SupportPresenceStatus.Offline;
        WasAutoAway = false;
        UpdatedAtUtc = utcNow;
    }
}

public class SupportAgentCategory
{
    public Guid Id { get; private set; }
    public string AgentUserId { get; private set; } = null!;
    public Guid CategoryId { get; private set; }

    private SupportAgentCategory() { }

    public static SupportAgentCategory Create(string agentUserId, Guid categoryId) => new()
    {
        Id = Guid.NewGuid(),
        AgentUserId = agentUserId,
        CategoryId = categoryId
    };
}

public class SupportAgentPreference
{
    public string UserId { get; private set; } = null!;
    public SupportPreferredView PreferredView { get; private set; } = SupportPreferredView.Inbox;
    public bool DetailsPanelCollapsed { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    private SupportAgentPreference() { }

    public static SupportAgentPreference Create(string userId, SupportPreferredView preferredView = SupportPreferredView.Inbox, bool detailsCollapsed = false)
    {
        return new SupportAgentPreference
        {
            UserId = userId,
            PreferredView = preferredView,
            DetailsPanelCollapsed = detailsCollapsed,
            UpdatedAtUtc = DateTime.UtcNow
        };
    }

    public void Update(SupportPreferredView preferredView, bool detailsCollapsed)
    {
        PreferredView = preferredView;
        DetailsPanelCollapsed = detailsCollapsed;
        UpdatedAtUtc = DateTime.UtcNow;
    }
}
