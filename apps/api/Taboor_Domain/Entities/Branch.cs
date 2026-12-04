namespace Taboor_Domain.Entities;

/// <summary>
/// Represents a physical service location belonging to a <see cref="Tenant"/>.
/// Fully encapsulated Rich Domain Entity: state changes are governed by explicit domain methods.
/// </summary>
public class Branch
{
    private readonly List<BranchWorkingHour> _workingHours = [];
    private readonly List<BranchService> _branchServices = [];

    public Guid Id { get; private set; }
    public Guid TenantId { get; private set; }
    public string Name { get; private set; } = null!;
    public string Address { get; private set; } = null!;
    public string? City { get; private set; }
    public string Phone { get; private set; } = null!;
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }
    public string? GoogleMapsUrl { get; private set; }
    public bool IsActive { get; private set; } = true;
    public DateTime CreatedAt { get; private set; }
    public DateTime? UpdatedAt { get; private set; }

    public Tenant Tenant { get; private set; } = null!;
    public IReadOnlyCollection<BranchWorkingHour> WorkingHours => _workingHours.AsReadOnly();
    public IReadOnlyCollection<BranchService> BranchServices => _branchServices.AsReadOnly();

    private Branch() { }

    public static Branch Create(
        Guid tenantId,
        string name,
        string address,
        string? city,
        string phone,
        double? latitude = null,
        double? longitude = null,
        string? googleMapsUrl = null)
    {
        return new Branch
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Name = name.Trim(),
            Address = address.Trim(),
            City = NormalizeOptional(city),
            Phone = phone.Trim(),
            Latitude = latitude,
            Longitude = longitude,
            GoogleMapsUrl = NormalizeOptional(googleMapsUrl),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };
    }

    public void Update(
        string name,
        string address,
        string? city,
        string phone,
        double? latitude,
        double? longitude,
        string? googleMapsUrl)
    {
        Name = name.Trim();
        Address = address.Trim();
        City = NormalizeOptional(city);
        Phone = phone.Trim();
        Latitude = latitude;
        Longitude = longitude;
        GoogleMapsUrl = NormalizeOptional(googleMapsUrl);
        UpdatedAt = DateTime.UtcNow;
    }

    public void SetWorkingHours(
        IEnumerable<(DayOfWeek DayOfWeek, bool IsOpen, TimeOnly? OpenTime, TimeOnly? CloseTime)> schedule)
    {
        var existingByDay = _workingHours.ToDictionary(h => h.DayOfWeek);
        var incomingDays = new HashSet<DayOfWeek>();

        foreach (var item in schedule)
        {
            incomingDays.Add(item.DayOfWeek);

            if (existingByDay.TryGetValue(item.DayOfWeek, out var existing))
            {
                existing.Update(item.IsOpen, item.OpenTime, item.CloseTime);
            }
            else
            {
                _workingHours.Add(BranchWorkingHour.Create(
                    Id,
                    item.DayOfWeek,
                    item.IsOpen,
                    item.OpenTime,
                    item.CloseTime));
            }
        }

        _workingHours.RemoveAll(h => !incomingDays.Contains(h.DayOfWeek));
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

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
