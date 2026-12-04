using MediatR;
using Taboor_Application.Features.Services.DTOs;

namespace Taboor_Application.Features.Services.Queries.GetServiceById;

public record GetServiceByIdQuery(Guid Id) : IRequest<ServiceDto>;
