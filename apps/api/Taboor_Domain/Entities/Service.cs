namespace Taboor_Domain.Entities;

/// <summary>
/// Represents a queued service offered by a <see cref="Tenant"/>.
/// Fully encapsulated Rich Domain Entity: state changes are governed by explicit domain methods.
/// </summary>
public class Service
{
    private readonly List<BranchService> _branchServices = [];

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Name { get; private set; } = null!;
    public string? Description { get; private set; }
    public string TicketPrefix { get; private set; } = null!;
    public int EstimatedDurationMinutes { get; private set; }
    public decimal? Price { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }

    public Tenant Tenant { get; private set; } = null!;
    public IReadOnlyCollection<BranchService> BranchServices => _branchServices.AsReadOnly();

    private Service() { }

    public static Service Create(
        Guid tenantId,
        string name,
        string? description,
        string ticketPrefix,
        int estimatedDurationMinutes,
        decimal? price = null)
    {
        return new Service
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Name = name.Trim(),
            Description = NormalizeOptional(description),
            TicketPrefix = ticketPrefix.Trim().ToUpperInvariant(),
            EstimatedDurationMinutes = estimatedDurationMinutes,
            Price = price,
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
    }

    public void Update(
        string name,
        string? description,
        string ticketPrefix,
        int estimatedDurationMinutes,
        decimal? price)
    {
        Name = name.Trim();
        Description = NormalizeOptional(description);
        TicketPrefix = ticketPrefix.Trim().ToUpperInvariant();
        EstimatedDurationMinutes = estimatedDurationMinutes;
        Price = price;
        UpdatedAt = DateTime.UtcNow;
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

    public void SetBranchAssignment(Guid branchId, bool isActive)
    {
        var existing = _branchServices.FirstOrDefault(bs => bs.BranchId == branchId);

        if (existing is not null)
        {
            if (isActive)
            {
                existing.Activate();
            }
            else
            {
                existing.Deactivate();
            }

            UpdatedAt = DateTime.UtcNow;
            return;
        }

        if (isActive)
        {
            _branchServices.Add(BranchService.Create(TenantId, branchId, Id, true));
            UpdatedAt = DateTime.UtcNow;
        }
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
