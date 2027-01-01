using MediatR;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Common;
using Taboor_Application.Features.History.DTOs;
using Taboor_Application.Features.History.Registry;

namespace Taboor_Application.Features.History.Queries.GetHistoryFilters;

public sealed record GetHistoryFiltersQuery : IRequest<HistoryFiltersDto>;

public sealed class GetHistoryFiltersQueryHandler(
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IHistoryEventRegistry registry,
    IHistoryLocalizer localizer)
    : IRequestHandler<GetHistoryFiltersQuery, HistoryFiltersDto>
{
    public async Task<HistoryFiltersDto> Handle(GetHistoryFiltersQuery request, CancellationToken ct)
    {
        var access = await HistoryAuthorizationHelper.ResolvePlatformAccessAsync(
            currentUserService, permissionService, ct);

        var modules = HistoryModuleKeys.PlatformModules
            .Where(m => access.AllowedModules.Contains(m))
            .Select(m => new HistoryFilterOptionDto(m, localizer.GetModuleLabel(m)))
            .ToList();

        var actions = registry.AllActionKeys
            .Select(a => new HistoryFilterOptionDto(a, localizer.GetActionLabel(a)))
            .OrderBy(o => o.Label, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return new HistoryFiltersDto(modules, actions);
    }
}
