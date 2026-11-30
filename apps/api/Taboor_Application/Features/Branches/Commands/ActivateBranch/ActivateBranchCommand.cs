using MediatR;
using Taboor_Application.Features.Branches.DTOs;

namespace Taboor_Application.Features.Branches.Commands.ActivateBranch;

public record ActivateBranchCommand(Guid Id) : IRequest<BranchDto>;
