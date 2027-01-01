using MediatR;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Plans.DTOs;

namespace Taboor_Application.Features.Plans.Queries.GetAllPlans;

public record GetAllPlansQuery(
    bool OnlyActive = false,
    int PageNumber = 1,
    int PageSize = 10,
    string? Search = null,
    string? Status = null,
    string? Billing = null,
    string? SortBy = "createdAt",
    bool SortDescending = true
) : IRequest<PagedResult<PlanDto>>;
