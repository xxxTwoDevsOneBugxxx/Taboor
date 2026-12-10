using MediatR;
using Taboor_Application.Features.Plans.DTOs;

namespace Taboor_Application.Features.Plans.Commands.CreatePlan;

public record CreatePlanCommand(
    string Name,
    string? Description,
    bool IsActive,
    IReadOnlyList<PlanPriceInput> Prices,
    PlanLimitsInput Limits,
    IReadOnlyList<string>? FeatureKeys = null
) : IRequest<PlanDto>;
