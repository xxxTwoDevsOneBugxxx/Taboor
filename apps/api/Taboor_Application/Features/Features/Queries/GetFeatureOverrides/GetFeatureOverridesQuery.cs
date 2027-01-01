using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.Features.DTOs;
using Taboor_Application.Features.Features.Registry;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Features.Queries.GetFeatureOverrides;

public sealed record GetFeatureOverridesQuery(
    FeatureOverrideScope? Scope = null,
    Guid? TenantId = null,
    Guid? BranchId = null,
    string? FeatureKey = null,
    FeatureOverrideState? State = null,
    bool ActiveOnly = true,
    string? Search = null,
    int PageNumber = 1,
    int PageSize = 10
) : IRequest<PagedResult<FeatureOverrideDto>>;

public sealed class GetFeatureOverridesQueryHandler(
    IApplicationDbContext context,
    IFeatureRegistry registry,
    IFeatureLocalizer localizer,
    IFeatureResolutionService resolutionService)
    : IRequestHandler<GetFeatureOverridesQuery, PagedResult<FeatureOverrideDto>>
{
    public async Task<PagedResult<FeatureOverrideDto>> Handle(GetFeatureOverridesQuery request, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var page = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query = context.FeatureOverrides
            .AsNoTracking()
            .Include(o => o.Tenant)
            .Include(o => o.Branch)
            .AsQueryable();

        if (request.Scope.HasValue)
        {
            query = query.Where(o => o.Scope == request.Scope.Value);
        }

        if (request.TenantId.HasValue)
        {
            query = query.Where(o => o.TenantId == request.TenantId.Value);
        }

        if (request.BranchId.HasValue)
        {
            query = query.Where(o => o.BranchId == request.BranchId.Value);
        }

        if (!string.IsNullOrWhiteSpace(request.FeatureKey))
        {
            var fk = request.FeatureKey.Trim();
            query = query.Where(o => o.FeatureKey == fk);
        }

        if (request.State.HasValue)
        {
            query = query.Where(o => o.State == request.State.Value);
        }

        if (request.ActiveOnly)
        {
            query = query.Where(o => o.IsActive && (!o.ExpiresAt.HasValue || o.ExpiresAt.Value > now));
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var s = request.Search.Trim().ToLower();
            query = query.Where(o =>
                o.Tenant.Name.ToLower().Contains(s) ||
                (o.Branch != null && o.Branch.Name.ToLower().Contains(s)) ||
                o.FeatureKey.ToLower().Contains(s) ||
                o.Reason.ToLower().Contains(s));
        }

        var totalCount = await query.CountAsync(ct);

        var rows = await query
            .OrderByDescending(o => o.IsActive)
            .ThenByDescending(o => o.UpdatedAt ?? o.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var items = new List<FeatureOverrideDto>(rows.Count);
        foreach (var row in rows)
        {
            var def = registry.FindByKey(row.FeatureKey);
            var featureName = def is not null ? localizer.GetName(def) : row.FeatureKey;
            var resolved = await resolutionService.ResolveAsync(row.FeatureKey, row.TenantId, row.BranchId, ct);

            items.Add(new FeatureOverrideDto(
                Id: row.Id,
                FeatureKey: row.FeatureKey,
                FeatureName: featureName,
                Scope: row.Scope,
                TenantId: row.TenantId,
                TenantName: row.Tenant.Name,
                BranchId: row.BranchId,
                BranchName: row.Branch?.Name,
                State: row.State,
                RestrictionMode: row.RestrictionMode,
                Reason: row.Reason,
                EffectiveFrom: row.EffectiveFrom,
                ExpiresAt: row.ExpiresAt,
                IsActive: row.IsActive,
                IsExpired: row.ExpiresAt.HasValue && row.ExpiresAt.Value <= now,
                RevokedAt: row.RevokedAt,
                RevocationReason: row.RevocationReason,
                CreatedAt: row.CreatedAt,
                UpdatedAt: row.UpdatedAt,
                ConcurrencyStamp: row.ConcurrencyStamp,
                EffectiveAccessMode: resolved.EffectiveAccessMode,
                EffectiveReasonCode: resolved.ReasonCode,
                EffectiveReasonMessage: resolved.LocalizedMessage));
        }

        return new PagedResult<FeatureOverrideDto>(items, page, pageSize, totalCount);
    }
}
