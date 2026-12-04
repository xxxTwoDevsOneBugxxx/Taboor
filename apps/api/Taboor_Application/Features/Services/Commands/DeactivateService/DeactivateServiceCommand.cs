using MediatR;
using Taboor_Application.Features.Services.DTOs;

namespace Taboor_Application.Features.Services.Commands.DeactivateService;

public record DeactivateServiceCommand(Guid Id) : IRequest<ServiceDto>;
