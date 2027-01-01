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

namespace Taboor_Application.Features.Settings.Commands.UpdatePlatformSettingSection;

public sealed record UpdatePlatformSettingSectionCommand(
    string SectionKey,
    IReadOnlyDictionary<string, string?> Values,
    string? ExpectedConcurrencyStamp,
    string? Reason = null) : IRequest<PlatformSettingSectionDetailDto>;

public sealed class UpdatePlatformSettingSectionValidator : AbstractValidator<UpdatePlatformSettingSectionCommand>
{
    public UpdatePlatformSettingSectionValidator()
    {
        RuleFor(x => x.SectionKey).NotEmpty().MaximumLength(64);
        RuleFor(x => x.Values).NotNull();
        RuleFor(x => x.ExpectedConcurrencyStamp).NotEmpty().MaximumLength(64);
        RuleFor(x => x.Reason).MaximumLength(500);
    }
}

public sealed class UpdatePlatformSettingSectionCommandHandler(
    IPlatformSettingsRegistry registry,
    IPlatformSettingsService settingsService,
    ICurrentUserService currentUser,
    IPlatformPermissionService permissionService,
    IStringLocalizer<SettingsResources> localizer)
    : IRequestHandler<UpdatePlatformSettingSectionCommand, PlatformSettingSectionDetailDto>
{
    public async Task<PlatformSettingSectionDetailDto> Handle(UpdatePlatformSettingSectionCommand request, CancellationToken ct)
    {
        var section = registry.FindSection(request.SectionKey)
            ?? throw AppException.NotFound(localizer["Errors.SectionNotFound", request.SectionKey]);

        var userId = currentUser.UserId
            ?? throw AppException.Unauthorized(localizer["Errors.Unauthorized"]);

        var canManage = await permissionService.HasPermissionAsync(userId, section.RequiredManagePermission, ct) &&
                        await permissionService.HasPermissionAsync(userId, Permissions.Settings.Manage, ct);

        if (!canManage)
        {
            throw AppException.Forbidden(localizer["Errors.ForbiddenManage"]);
        }

        var canRestoreDefaults = await permissionService.HasPermissionAsync(userId, Permissions.Settings.RestoreDefaults, ct) &&
                                 await permissionService.HasPermissionAsync(userId, section.RequiredRestorePermission, ct);

        return await settingsService.UpdateSectionAsync(
            section.Key,
            request.Values,
            request.ExpectedConcurrencyStamp,
            request.Reason,
            userId,
            actorDisplayName: null,
            canManage: true,
            canRestoreDefaults: canRestoreDefaults,
            ct);
    }
}
