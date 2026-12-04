namespace Taboor_Application.Features.Branches.DTOs;

public record BranchWorkingHourDto(
    DayOfWeek DayOfWeek,
    bool IsOpen,
    string? OpenTime,
    string? CloseTime);

public record BranchDto(
    Guid Id,
    Guid TenantId,
    string Name,
    string Address,
    string? City,
    string Phone,
    double? Latitude,
    double? Longitude,
    string? GoogleMapsUrl,
    bool IsActive,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    IReadOnlyList<BranchWorkingHourDto> WorkingHours,
    int ActiveServicesCount = 0);

public record ResolvedMapLocationDto(
    double Latitude,
    double Longitude,
    string ResolvedUrl,
    string? PlaceName);
