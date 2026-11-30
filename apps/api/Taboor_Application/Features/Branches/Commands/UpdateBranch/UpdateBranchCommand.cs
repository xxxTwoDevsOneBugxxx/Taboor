using MediatR;
using Taboor_Application.Features.Branches.DTOs;

namespace Taboor_Application.Features.Branches.Commands.UpdateBranch;

public record UpdateBranchCommand(
    Guid Id,
    string Name,
    string Address,
    string? City,
    string Phone,
    double? Latitude,
    double? Longitude,
    string? GoogleMapsUrl,
    IReadOnlyList<BranchWorkingHourDto> WorkingHours) : IRequest<BranchDto>;
