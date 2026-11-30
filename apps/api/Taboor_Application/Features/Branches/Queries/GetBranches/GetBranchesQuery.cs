using MediatR;
using Taboor_Application.Features.Branches.DTOs;

namespace Taboor_Application.Features.Branches.Queries.GetBranches;

public record GetBranchesQuery(string? Search = null, bool? IsActive = null)
    : IRequest<IReadOnlyList<BranchDto>>;
