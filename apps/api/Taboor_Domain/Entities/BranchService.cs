namespace Taboor_Domain.Entities;

/// <summary>
/// Represents the assignment of a catalog <see cref="Service"/> to a physical <see cref="Branch"/>.
/// </summary>
public class BranchService
{
    public Guid TenantId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid ServiceId { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTime AssignedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }

    public Branch Branch { get; private set; } = null!;
    public Service Service { get; private set; } = null!;

    private BranchService() { }

    public static BranchService Create(Guid tenantId, Guid branchId, Guid serviceId, bool isActive = true)
    {
        return new BranchService
        {
            TenantId = tenantId,
            BranchId = branchId,
            ServiceId = serviceId,
            IsActive = isActive,
            AssignedAt = DateTime.UtcNow
        };
    }

    public void Activate()
    {
        IsActive = true;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Deactivate()
    {
        IsActive = false;
        UpdatedAt = DateTime.UtcNow;
    }
}
