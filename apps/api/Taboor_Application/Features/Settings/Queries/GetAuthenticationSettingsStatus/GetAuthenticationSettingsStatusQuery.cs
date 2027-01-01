using MediatR;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.Authentication;
using Taboor_Application.Features.Settings.DTOs;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Resources;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Settings.Queries.GetAuthenticationSettingsStatus;

public sealed record GetAuthenticationSettingsStatusQuery() : IRequest<AuthenticationSettingsStatusDto>;

public sealed class GetAuthenticationSettingsStatusQueryHandler(
    IPlatformSettingsService settingsService,
    IAuthenticationPolicyService authenticationPolicyService,
    ICurrentUserService currentUser,
    IPlatformPermissionService permissionService,
    IStringLocalizer<SettingsResources> localizer)
    : IRequestHandler<GetAuthenticationSettingsStatusQuery, AuthenticationSettingsStatusDto>
{
    public async Task<AuthenticationSettingsStatusDto> Handle(
        GetAuthenticationSettingsStatusQuery request,
        CancellationToken ct)
    {
        var userId = currentUser.UserId
            ?? throw AppException.Unauthorized(localizer["Errors.Unauthorized"]);

        var canView = await permissionService.HasPermissionAsync(userId, Permissions.Settings.View, ct) &&
                      await permissionService.HasPermissionAsync(userId, Permissions.Settings.Authentication.View, ct);

        if (!canView)
        {
            throw AppException.Forbidden(localizer["Errors.ForbiddenView"]);
        }

        var settings = await settingsService.GetAuthenticationSettingsAsync(ct);
        return await authenticationPolicyService.GetAdminStatusAsync(settings, ct);
    }
}
