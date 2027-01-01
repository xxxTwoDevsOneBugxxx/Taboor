using Microsoft.AspNetCore.Identity;

namespace Taboor_Domain.Entities;

/// <summary>
/// Represents an application role, extending ASP.NET Core IdentityRole with
/// metadata and activation lifecycle management. Roles use permanent deletion
/// under controlled conditions rather than soft delete.
/// </summary>
public class ApplicationRole : IdentityRole
{
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsSystemRole { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    public ApplicationRole()
    {
    }

    public ApplicationRole(string roleName) : base(roleName)
    {
    }

    public static ApplicationRole CreateCustom(string name, string? description = null)
    {
        return new ApplicationRole
        {
            Name = name.Trim(),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            IsActive = true,
            IsSystemRole = false,
            CreatedAt = DateTime.UtcNow
        };
    }

    public static ApplicationRole CreateSystem(string name, string? description = null)
    {
        return new ApplicationRole
        {
            Name = name.Trim(),
            Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            IsActive = true,
            IsSystemRole = true,
            CreatedAt = DateTime.UtcNow
        };
    }

    public void UpdateDetails(string name, string? description)
    {
        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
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

    public void MarkAsSystemRole(string? description = null)
    {
        IsSystemRole = true;
        IsActive = true;
        if (CreatedAt == default)
        {
            CreatedAt = DateTime.UtcNow;
        }

        if (string.IsNullOrWhiteSpace(Description) && !string.IsNullOrWhiteSpace(description))
        {
            Description = description.Trim();
        }
    }
}
