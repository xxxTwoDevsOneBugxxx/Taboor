using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Common;
using Taboor_Application.Features.History.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.History.Queries.GetHistoryById;

public sealed record GetHistoryByIdQuery(Guid Id) : IRequest<HistoryDetailDto>;

public sealed class GetHistoryByIdQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IHistoryLocalizer localizer)
    : IRequestHandler<GetHistoryByIdQuery, HistoryDetailDto>
{
    public async Task<HistoryDetailDto> Handle(GetHistoryByIdQuery request, CancellationToken ct)
    {
        var access = await HistoryAuthorizationHelper.ResolvePlatformAccessAsync(
            currentUserService, permissionService, ct);

        var log = await context.AuditLogs
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == request.Id, ct);

        if (log is null || log.Scope != HistoryScope.Platform)
        {
            throw AppException.NotFound("History record not found.");
        }

        if (!access.AllowedModules.Contains(log.ModuleKey))
        {
            throw AppException.Forbidden("You do not have permission to view history for this module.");
        }

        return HistoryQueryProjector.ToDetailDto(log, localizer, access.AllowedModules, access.CanViewSensitiveData);
    }
}
