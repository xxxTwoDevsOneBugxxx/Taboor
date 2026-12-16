using FluentValidation;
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

namespace Taboor_Application.Features.Settings.Commands.ResetPlatformSettingSection;

public sealed record ResetPlatformSettingSectionCommand(
    string SectionKey,
    IReadOnlyList<string>? SettingKeys,
    string? ExpectedConcurrencyStamp,
    string? Reason = null) : IRequest<PlatformSettingSectionDetailDto>;

public sealed class ResetPlatformSettingSectionValidator : AbstractValidator<ResetPlatformSettingSectionCommand>
{
    public ResetPlatformSettingSectionValidator()
    {
        RuleFor(x => x.SectionKey).NotEmpty().MaximumLength(64);
        RuleFor(x => x.ExpectedConcurrencyStamp).NotEmpty().MaximumLength(64);
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public sealed class ResetPlatformSettingSectionCommandHandler(
    IPlatformSettingsRegistry registry,
    IPlatformSettingsService settingsService,
    ICurrentUserService currentUser,
    IPlatformPermissionService permissionService,
    IStringLocalizer<SettingsResources> localizer)
    : IRequestHandler<ResetPlatformSettingSectionCommand, PlatformSettingSectionDetailDto>
{
    public async Task<PlatformSettingSectionDetailDto> Handle(ResetPlatformSettingSectionCommand request, CancellationToken ct)
    {
        var section = registry.FindSection(request.SectionKey)
            ?? throw AppException.NotFound(localizer["Errors.SectionNotFound", request.SectionKey]);

        var userId = currentUser.UserId
            ?? throw AppException.Unauthorized(localizer["Errors.Unauthorized"]);

        var canRestoreDefaults = await permissionService.HasPermissionAsync(userId, Permissions.Settings.RestoreDefaults, ct) &&
                                 await permissionService.HasPermissionAsync(userId, section.RequiredRestorePermission, ct);
        if (!canRestoreDefaults)
        {
            throw AppException.Forbidden(localizer["Errors.ForbiddenRestore"]);
        }

        var canManage = await permissionService.HasPermissionAsync(userId, section.RequiredManagePermission, ct) &&
                        await permissionService.HasPermissionAsync(userId, Permissions.Settings.Manage, ct);

        return await settingsService.ResetSectionAsync(
            section.Key,
            request.SettingKeys,
            request.ExpectedConcurrencyStamp,
            request.Reason,
            userId,
            actorDisplayName: null,
            canManage: canManage,
            canRestoreDefaults: true,
            ct);
    }
}
