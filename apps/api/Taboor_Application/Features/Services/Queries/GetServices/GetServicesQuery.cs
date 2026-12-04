using MediatR;
using Taboor_Application.Features.Services.DTOs;

namespace Taboor_Application.Features.Services.Queries.GetServices;

public record GetServicesQuery(
    string? Search = null,
    bool? IsActive = null,
    Guid? BranchId = null) : IRequest<IReadOnlyList<ServiceDto>>;
