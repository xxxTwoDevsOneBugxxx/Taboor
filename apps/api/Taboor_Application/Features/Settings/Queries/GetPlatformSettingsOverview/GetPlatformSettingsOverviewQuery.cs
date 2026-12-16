using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.DTOs;
using Taboor_Application.Features.Settings.Registry;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.Resources;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Settings.Queries.GetPlatformSettingsOverview;

public sealed record GetPlatformSettingsOverviewQuery() : IRequest<PlatformSettingsOverviewDto>;

public sealed class GetPlatformSettingsOverviewQueryHandler(
    IApplicationDbContext context,
    IPlatformSettingsRegistry registry,
    IPlatformSettingsCache cache,
    ICurrentUserService currentUser,
    IPlatformPermissionService permissionService,
    IStringLocalizer<SettingsResources> localizer)
    : IRequestHandler<GetPlatformSettingsOverviewQuery, PlatformSettingsOverviewDto>
{
    public async Task<PlatformSettingsOverviewDto> Handle(GetPlatformSettingsOverviewQuery request, CancellationToken ct)
    {
        var userId = currentUser.UserId;
        var persistedSections = await context.PlatformSettingSections
            .AsNoTracking()
            .ToDictionaryAsync(s => s.SectionKey, StringComparer.OrdinalIgnoreCase, ct);

        var overrideCounts = await context.PlatformSettingEntries
            .AsNoTracking()
            .GroupBy(e => e.SectionKey)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, StringComparer.OrdinalIgnoreCase, ct);

        var sections = new List<PlatformSettingSectionSummaryDto>(registry.Sections.Count);
        foreach (var sec in registry.Sections)
        {
            var canView = !string.IsNullOrEmpty(userId) &&
                          await permissionService.HasPermissionAsync(userId, Permissions.Settings.View, ct) &&
                          await permissionService.HasPermissionAsync(userId, sec.RequiredViewPermission, ct);
            var canManage = !string.IsNullOrEmpty(userId) &&
                            await permissionService.HasPermissionAsync(userId, Permissions.Settings.Manage, ct) &&
                            await permissionService.HasPermissionAsync(userId, sec.RequiredManagePermission, ct);

            persistedSections.TryGetValue(sec.Key, out var row);
            overrideCounts.TryGetValue(sec.Key, out var overriddenCount);

            var title = localizer[sec.TitleKey];
            var desc = localizer[sec.DescriptionKey];

            sections.Add(new PlatformSettingSectionSummaryDto(
                SectionKey: sec.Key,
                GroupKey: sec.GroupKey,
                Order: sec.Order,
                Title: title.ResourceNotFound ? sec.TitleKey : title.Value,
                Description: desc.ResourceNotFound ? sec.DescriptionKey : desc.Value,
                IconName: sec.IconName,
                IsImplemented: sec.IsImplemented,
                PlannedStep: sec.PlannedStep,
                CanView: canView,
                CanManage: canManage,
                Version: row?.Version ?? 0L,
                ConcurrencyStamp: row?.ConcurrencyStamp ?? PlatformSettingsService.InitialConcurrencyStamp,
                OverriddenCount: overriddenCount,
                UpdatedAtUtc: row?.UpdatedAtUtc,
                UpdatedByDisplayName: row?.UpdatedByDisplayName));
        }

        var infrastructure = new PlatformSettingsInfrastructureStatusDto(
            PersistenceModel: "SectionHeaderAndSparseOverrides",
            CacheStrategy: "InMemorySectionCacheWithPostCommitInvalidation",
            CacheTtlSeconds: (int)cache.CacheLifetime.TotalSeconds,
            MultiInstanceImmediateConsistency: false,
            RegisteredSectionsCount: registry.Sections.Count,
            ActiveProductionSettingsCount: registry.Settings.Count,
            PrecedenceOrder:
            [
                "InfrastructureAndSecrets",
                "PersistedPlatformOverrides",
                "CodeDefinedDefaults"
            ]);

        return new PlatformSettingsOverviewDto(infrastructure, sections);
    }
}
