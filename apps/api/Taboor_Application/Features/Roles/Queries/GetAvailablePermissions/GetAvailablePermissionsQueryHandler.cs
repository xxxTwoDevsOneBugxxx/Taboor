using MediatR;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Roles.DTOs;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Roles.Queries.GetAvailablePermissions;

public class GetAvailablePermissionsQueryHandler(IPermissionLocalizer localizer)
    : IRequestHandler<GetAvailablePermissionsQuery, IReadOnlyList<PermissionItemDto>>,
      IRequestHandler<GetGroupedPermissionsQuery, IReadOnlyList<PermissionGroupDto>>
{
    public Task<IReadOnlyList<PermissionItemDto>> Handle(
        GetAvailablePermissionsQuery request,
        CancellationToken ct)
    {
        IReadOnlyList<PermissionItemDto> items = PermissionRegistry.Default.All
            .Select(def => new PermissionItemDto(
                def.Key,
                def.Group,
                localizer.GetGroupName(def),
                localizer.GetDisplayName(def),
                localizer.GetDescription(def)))
            .ToList();

        return Task.FromResult(items);
    }

    public Task<IReadOnlyList<PermissionGroupDto>> Handle(
        GetGroupedPermissionsQuery request,
        CancellationToken ct)
    {
        IReadOnlyList<PermissionGroupDto> groups = PermissionRegistry.Default.GetGrouped()
            .Select(group =>
            {
                var first = group.First();
                var groupName = localizer.GetGroupName(first);
                var permissions = group.Select(def => new PermissionItemDto(
                    def.Key,
                    def.Group,
                    groupName,
                    localizer.GetDisplayName(def),
                    localizer.GetDescription(def))).ToList();

                return new PermissionGroupDto(group.Key, groupName, permissions);
            })
            .ToList();

        return Task.FromResult(groups);
    }
}
