using Taboor_Application.Features.Branches.DTOs;

namespace Taboor_Application.Features.Branches.Requests;

/// <summary>
/// HTTP request body payload for updating a branch.
/// Separate from <see cref="Commands.UpdateBranch.UpdateBranchCommand"/> because Id comes from the route.
/// </summary>
public record UpdateBranchRequest(
    string Name,
    string Address,
    string? City,
    string Phone,
    double? Latitude,
    double? Longitude,
    string? GoogleMapsUrl,
    IReadOnlyList<BranchWorkingHourDto> WorkingHours);
