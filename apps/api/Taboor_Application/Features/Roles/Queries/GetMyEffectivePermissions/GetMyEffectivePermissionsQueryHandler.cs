using MediatR;
using Taboor_Application.Common.Interfaces;

namespace Taboor_Application.Features.Roles.Queries.GetMyEffectivePermissions;

public class GetMyEffectivePermissionsQueryHandler(
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService)
    : IRequestHandler<GetMyEffectivePermissionsQuery, IReadOnlyList<string>>
{
    public async Task<IReadOnlyList<string>> Handle(
        GetMyEffectivePermissionsQuery request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(currentUserService.UserId))
        {
            return Array.Empty<string>();
        }

        var permissions = await permissionService.GetEffectivePermissionsAsync(currentUserService.UserId, ct);
        return permissions.OrderBy(p => p, StringComparer.Ordinal).ToList();
    }
}
