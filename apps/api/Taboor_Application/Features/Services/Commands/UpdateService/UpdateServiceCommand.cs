using MediatR;
using Taboor_Application.Features.Services.DTOs;

namespace Taboor_Application.Features.Services.Commands.UpdateService;

public record UpdateServiceCommand(
    Guid Id,
    string Name,
    string? Description,
    string TicketPrefix,
    int EstimatedDurationMinutes,
    decimal? Price = null,
    IReadOnlyList<Guid>? BranchIds = null) : IRequest<ServiceDto>;
