using MediatR;
using Taboor_Application.Features.Branches.DTOs;

namespace Taboor_Application.Features.Branches.Commands.DeactivateBranch;

public record DeactivateBranchCommand(Guid Id) : IRequest<BranchDto>;
