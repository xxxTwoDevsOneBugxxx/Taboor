namespace Taboor_Domain.Entities.Support;

public class SupportTeam
{
    public Guid Id { get; private set; }
    public string Code { get; private set; } = null!;
    public string NameEn { get; private set; } = null!;
    public string NameAr { get; private set; } = null!;
    public string? DescriptionEn { get; private set; }
    public string? DescriptionAr { get; private set; }
    public bool IsActive { get; private set; } = true;
    public string? WorkingHoursJson { get; private set; }
    public Guid? EscalationTargetTeamId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? UpdatedAtUtc { get; private set; }

    private readonly List<SupportTeamMember> _members = [];
    public IReadOnlyCollection<SupportTeamMember> Members => _members.AsReadOnly();

    private readonly List<SupportTeamCategory> _categories = [];
    public IReadOnlyCollection<SupportTeamCategory> Categories => _categories.AsReadOnly();

    private SupportTeam() { }

    public static SupportTeam Create(
        string code,
        string nameEn,
        string nameAr,
        string? descriptionEn,
        string? descriptionAr,
        string? workingHoursJson = null,
        Guid? escalationTargetTeamId = null,
        bool isActive = true)
    {
        return new SupportTeam
        {
            Id = Guid.NewGuid(),
            Code = code.Trim().ToLowerInvariant(),
            NameEn = nameEn.Trim(),
            NameAr = nameAr.Trim(),
            DescriptionEn = string.IsNullOrWhiteSpace(descriptionEn) ? null : descriptionEn.Trim(),
            DescriptionAr = string.IsNullOrWhiteSpace(descriptionAr) ? null : descriptionAr.Trim(),
            WorkingHoursJson = string.IsNullOrWhiteSpace(workingHoursJson) ? null : workingHoursJson.Trim(),
            EscalationTargetTeamId = escalationTargetTeamId,
            IsActive = isActive,
            CreatedAtUtc = DateTime.UtcNow
        };
    }

    public void Update(
        string nameEn,
        string nameAr,
        string? descriptionEn,
        string? descriptionAr,
        string? workingHoursJson,
        Guid? escalationTargetTeamId)
    {
        NameEn = nameEn.Trim();
        NameAr = nameAr.Trim();
        DescriptionEn = string.IsNullOrWhiteSpace(descriptionEn) ? null : descriptionEn.Trim();
        DescriptionAr = string.IsNullOrWhiteSpace(descriptionAr) ? null : descriptionAr.Trim();
        WorkingHoursJson = string.IsNullOrWhiteSpace(workingHoursJson) ? null : workingHoursJson.Trim();
        EscalationTargetTeamId = escalationTargetTeamId == Id ? null : escalationTargetTeamId;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void Activate()
    {
        IsActive = true;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void Deactivate()
    {
        IsActive = false;
        UpdatedAtUtc = DateTime.UtcNow;
    }
}

public class SupportTeamMember
{
    public Guid Id { get; private set; }
    public Guid TeamId { get; private set; }
    public string AgentUserId { get; private set; } = null!;
    public bool IsTeamLead { get; private set; }
    public DateTime JoinedAtUtc { get; private set; }

    private SupportTeamMember() { }

    public static SupportTeamMember Create(Guid teamId, string agentUserId, bool isTeamLead = false)
    {
        return new SupportTeamMember
        {
            Id = Guid.NewGuid(),
            TeamId = teamId,
            AgentUserId = agentUserId,
            IsTeamLead = isTeamLead,
            JoinedAtUtc = DateTime.UtcNow
        };
    }

    public void SetTeamLead(bool isTeamLead) => IsTeamLead = isTeamLead;
}

public class SupportTeamCategory
{
    public Guid Id { get; private set; }
    public Guid TeamId { get; private set; }
    public Guid CategoryId { get; private set; }

    private SupportTeamCategory() { }

    public static SupportTeamCategory Create(Guid teamId, Guid categoryId) => new()
    {
        Id = Guid.NewGuid(),
        TeamId = teamId,
        CategoryId = categoryId
    };
}
