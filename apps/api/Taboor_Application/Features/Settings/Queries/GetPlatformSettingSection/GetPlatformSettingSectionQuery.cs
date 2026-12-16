using MediatR;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.DTOs;
using Taboor_Application.Features.Settings.Registry;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Resources;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Settings.Queries.GetPlatformSettingSection;

public sealed record GetPlatformSettingSectionQuery(string SectionKey) : IRequest<PlatformSettingSectionDetailDto>;

public sealed class GetPlatformSettingSectionQueryHandler(
    IPlatformSettingsRegistry registry,
    IPlatformSettingsService settingsService,
    ICurrentUserService currentUser,
    IPlatformPermissionService permissionService,
    IStringLocalizer<SettingsResources> localizer)
    : IRequestHandler<GetPlatformSettingSectionQuery, PlatformSettingSectionDetailDto>
{
    public async Task<PlatformSettingSectionDetailDto> Handle(GetPlatformSettingSectionQuery request, CancellationToken ct)
    {
        var section = registry.FindSection(request.SectionKey)
            ?? throw AppException.NotFound(localizer["Errors.SectionNotFound", request.SectionKey]);

        var userId = currentUser.UserId
            ?? throw AppException.Unauthorized(localizer["Errors.Unauthorized"]);

        var canView = await permissionService.HasPermissionAsync(userId, Permissions.Settings.View, ct) &&
                      await permissionService.HasPermissionAsync(userId, section.RequiredViewPermission, ct);

        if (!canView)
        {
            throw AppException.Forbidden(localizer["Errors.ForbiddenView"]);
        }

        var canManage = await permissionService.HasPermissionAsync(userId, Permissions.Settings.Manage, ct) &&
                        await permissionService.HasPermissionAsync(userId, section.RequiredManagePermission, ct);
        var canRestoreDefaults = await permissionService.HasPermissionAsync(userId, Permissions.Settings.RestoreDefaults, ct) &&
                                 await permissionService.HasPermissionAsync(userId, section.RequiredRestorePermission, ct);

        return await settingsService.GetSectionDetailAsync(section.Key, canManage, canRestoreDefaults, ct);
    }
}
