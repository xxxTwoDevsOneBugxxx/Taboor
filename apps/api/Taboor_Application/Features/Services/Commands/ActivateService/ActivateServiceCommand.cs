using MediatR;
using Taboor_Application.Features.Services.DTOs;

namespace Taboor_Application.Features.Services.Commands.ActivateService;

public record ActivateServiceCommand(Guid Id) : IRequest<ServiceDto>;
