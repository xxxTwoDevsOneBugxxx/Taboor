using MediatR;
using Taboor_Application.Features.Plans.DTOs;

namespace Taboor_Application.Features.Plans.Commands.UpdatePlan;

public record UpdatePlanCommand(
    int Id,
    string Name,
    string? Description,
    IReadOnlyList<PlanPriceInput>? Prices = null,
    PlanLimitsInput? Limits = null,
    string? ConcurrencyStamp = null
) : IRequest<PlanDto>;
