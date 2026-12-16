using MediatR;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Resources;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Settings.General;

public sealed record StageGeneralBrandingAssetCommand(
    string AssetKind,
    Stream Content,
    string FileName,
    long Length) : IRequest<StagedBrandingAssetResult>;

public sealed class StageGeneralBrandingAssetCommandHandler(
    IPlatformBrandingAssetStorage assetStorage,
    ICurrentUserService currentUser,
    IPlatformPermissionService permissionService,
    IStringLocalizer<SettingsResources> localizer)
    : IRequestHandler<StageGeneralBrandingAssetCommand, StagedBrandingAssetResult>
{
    public async Task<StagedBrandingAssetResult> Handle(StageGeneralBrandingAssetCommand request, CancellationToken ct)
    {
        var userId = currentUser.UserId
            ?? throw AppException.Unauthorized(localizer["Errors.Unauthorized"]);

        var canManage = await permissionService.HasPermissionAsync(userId, Permissions.Settings.Manage, ct) &&
                        await permissionService.HasPermissionAsync(userId, Permissions.Settings.General.Manage, ct);

        if (!canManage)
        {
            throw AppException.Forbidden(localizer["Errors.ForbiddenManage"]);
        }

        var kind = ParseAssetKind(request.AssetKind)
            ?? throw AppException.Validation("assetKind", localizer["Assets.InvalidAssetReference"]);

        return await assetStorage.StageAssetAsync(kind, request.Content, request.FileName, request.Length, ct);
    }

    private static BrandingAssetKind? ParseAssetKind(string? raw)
        => raw?.Trim().ToLowerInvariant() switch
        {
            "lightlogo" => BrandingAssetKind.LightLogo,
            "darklogo" => BrandingAssetKind.DarkLogo,
            "favicon" => BrandingAssetKind.Favicon,
            _ => null
        };
}

public sealed record GetGeneralBrandingAssetQuery(
    string AssetId,
    bool IsStaging) : IRequest<(Stream Stream, string ContentType)?>;

public sealed class GetGeneralBrandingAssetQueryHandler(
    IPlatformBrandingAssetStorage assetStorage,
    IPlatformSettingsService settingsService,
    ICurrentUserService currentUser,
    IPlatformPermissionService permissionService,
    IStringLocalizer<SettingsResources> localizer)
    : IRequestHandler<GetGeneralBrandingAssetQuery, (Stream Stream, string ContentType)?>
{
    public async Task<(Stream Stream, string ContentType)?> Handle(GetGeneralBrandingAssetQuery request, CancellationToken ct)
    {
        if (!assetStorage.IsValidAssetIdentifier(request.AssetId))
        {
            return null;
        }

        if (request.IsStaging)
        {
            var userId = currentUser.UserId
                ?? throw AppException.Unauthorized(localizer["Errors.Unauthorized"]);

            var canView = await permissionService.HasPermissionAsync(userId, Permissions.Settings.View, ct) &&
                          await permissionService.HasPermissionAsync(userId, Permissions.Settings.General.View, ct);

            if (!canView)
            {
                throw AppException.Forbidden(localizer["Errors.ForbiddenView"]);
            }

            return await assetStorage.OpenStagedAssetAsync(request.AssetId, ct);
        }

        // Public active asset delivery: allow only currently configured active asset IDs.
        var general = await settingsService.GetGeneralSettingsAsync(ct);
        var isActiveAsset =
            string.Equals(general.LightLogoAssetId, request.AssetId, StringComparison.Ordinal) ||
            string.Equals(general.DarkLogoAssetId, request.AssetId, StringComparison.Ordinal) ||
            string.Equals(general.FaviconAssetId, request.AssetId, StringComparison.Ordinal);

        if (!isActiveAsset)
        {
            return null;
        }

        return await assetStorage.OpenActiveAssetAsync(request.AssetId, ct);
    }
}
