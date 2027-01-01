namespace Taboor_Domain.Entities;

/// <summary>
/// Represents a platform-level subscription plan tier and its resource limits,
/// independent of its billing intervals (which live in PlanPrice).
/// </summary>
public class Plan
{
    private readonly List<PlanPrice> _prices = [];

    public int Id { get; private set; }

    public string Name { get; private set; } = null!;

    public string? Description { get; private set; }

    /// <summary>
    /// Maximum number of active branches permitted (null = unlimited, 0 = disabled).
    /// </summary>
    public int? MaxBranches { get; private set; }

    /// <summary>
    /// Maximum number of active staff members tenant-wide (null = unlimited, 0 = disabled).
    /// </summary>
    public int? MaxStaff { get; private set; }

    /// <summary>
    /// Maximum number of active staff members per branch (null = unlimited, 0 = disabled).
    /// </summary>
    public int? MaxStaffPerBranch { get; private set; }

    /// <summary>
    /// Maximum number of active services in the tenant catalog (null = unlimited, 0 = disabled).
    /// </summary>
    public int? MaxServices { get; private set; }

    /// <summary>
    /// Maximum number of active services assigned per branch (null = unlimited, 0 = disabled).
    /// </summary>
    public int? MaxServicesPerBranch { get; private set; }

    /// <summary>
    /// Maximum number of service counters tenant-wide (null = unlimited, 0 = disabled).
    /// </summary>
    public int? MaxCounters { get; private set; }

    /// <summary>
    /// Maximum number of service counters per branch (null = unlimited, 0 = disabled).
    /// </summary>
    public int? MaxCountersPerBranch { get; private set; }

    /// <summary>
    /// Maximum monthly queue tickets across the tenant (null = unlimited, 0 = disabled).
    /// </summary>
    public int? MaxMonthlyTickets { get; private set; }

    /// <summary>
    /// Maximum monthly scheduled appointments across the tenant (null = unlimited, 0 = disabled).
    /// </summary>
    public int? MaxMonthlyAppointments { get; private set; }

    public bool IsActive { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime? UpdatedAt { get; private set; }

    public string ConcurrencyStamp { get; private set; } = Guid.NewGuid().ToString("N");

    public IReadOnlyCollection<PlanPrice> Prices => _prices.AsReadOnly();

    private Plan() { }

    public static Plan Create(
        string name,
        string? description,
        PlanResourceLimits limits,
        bool isActive = false)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Plan name is required.", nameof(name));
        }

        if (limits.HasAnyNegativeLimit())
        {
            throw new ArgumentOutOfRangeException(nameof(limits), "Resource limits cannot be negative.");
        }

        return new Plan
        {
            Name = name.Trim(),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            MaxBranches = limits.MaxBranches,
            MaxStaff = limits.MaxStaff,
            MaxStaffPerBranch = limits.MaxStaffPerBranch,
            MaxServices = limits.MaxServices,
            MaxServicesPerBranch = limits.MaxServicesPerBranch,
            MaxCounters = limits.MaxCounters,
            MaxCountersPerBranch = limits.MaxCountersPerBranch,
            MaxMonthlyTickets = limits.MaxMonthlyTickets,
            MaxMonthlyAppointments = limits.MaxMonthlyAppointments,
            IsActive = isActive,
            CreatedAt = DateTime.UtcNow,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public PlanResourceLimits GetLimits() => new(
        MaxBranches,
        MaxStaff,
        MaxStaffPerBranch,
        MaxServices,
        MaxServicesPerBranch,
        MaxCounters,
        MaxCountersPerBranch,
        MaxMonthlyTickets,
        MaxMonthlyAppointments);

    public PlanPrice AddPrice(
        BillingCycle billingCycle,
        decimal amount,
        string currency = "EGP",
        bool isActive = true)
    {
        var normalizedCurrency = PlanPrice.NormalizeCurrency(currency);
        if (_prices.Any(p => p.BillingCycle == billingCycle && p.Currency == normalizedCurrency))
        {
            throw new InvalidOperationException(
                $"A pricing option for {billingCycle} ({normalizedCurrency}) already exists on this plan.");
        }

        var price = PlanPrice.Create(Id, billingCycle, amount, normalizedCurrency, isActive);
        _prices.Add(price);
        Touch();
        return price;
    }

    public void UpdateMetadata(string name, string? description)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Plan name is required.", nameof(name));
        }

        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        Touch();
    }

    public void UpdateLimits(PlanResourceLimits limits)
    {
        if (limits.HasAnyNegativeLimit())
        {
            throw new ArgumentOutOfRangeException(nameof(limits), "Resource limits cannot be negative.");
        }

        MaxBranches = limits.MaxBranches;
        MaxStaff = limits.MaxStaff;
        MaxStaffPerBranch = limits.MaxStaffPerBranch;
        MaxServices = limits.MaxServices;
        MaxServicesPerBranch = limits.MaxServicesPerBranch;
        MaxCounters = limits.MaxCounters;
        MaxCountersPerBranch = limits.MaxCountersPerBranch;
        MaxMonthlyTickets = limits.MaxMonthlyTickets;
        MaxMonthlyAppointments = limits.MaxMonthlyAppointments;
        Touch();
    }

    public bool Activate()
    {
        if (!_prices.Any(p => p.IsActive))
        {
            throw new InvalidOperationException("An active plan must have at least one active pricing option.");
        }

        if (IsActive) return false;

        IsActive = true;
        Touch();
        return true;
    }

    public bool Deactivate()
    {
        if (!IsActive) return false;

        IsActive = false;
        Touch();
        return true;
    }

    public void Touch()
    {
        UpdatedAt = DateTime.UtcNow;
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }
}
