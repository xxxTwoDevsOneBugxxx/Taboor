using MediatR;
using Taboor_Application.Features.Services.DTOs;

namespace Taboor_Application.Features.Services.Commands.CreateService;

public record CreateServiceCommand(
    string Name,
    string? Description,
    string TicketPrefix,
    int EstimatedDurationMinutes,
    decimal? Price = null,
    IReadOnlyList<Guid>? BranchIds = null) : IRequest<ServiceDto>;
