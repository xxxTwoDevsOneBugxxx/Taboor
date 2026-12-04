using MediatR;
using Taboor_Application.Features.Services.DTOs;

namespace Taboor_Application.Features.Services.Commands.SetServiceBranchAssignment;

public record SetServiceBranchAssignmentCommand(
    Guid ServiceId,
    Guid BranchId,
    bool IsActive) : IRequest<ServiceDto>;
