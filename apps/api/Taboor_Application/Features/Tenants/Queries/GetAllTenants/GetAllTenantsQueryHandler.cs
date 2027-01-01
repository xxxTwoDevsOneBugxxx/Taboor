using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Queries.GetAllTenants;

/// <summary>
/// Query handler executing server-side paginated, filtered, and sorted tenant retrieval
/// with permission-aware search/projections and batched enrichment (no N+1 queries).
/// </summary>
public class GetAllTenantsQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService)
    : IRequestHandler<GetAllTenantsQuery, PagedResult<TenantListItemDto>>
{
    public async Task<PagedResult<TenantListItemDto>> Handle(GetAllTenantsQuery request, CancellationToken ct)
    {
        var userId = currentUserService.UserId ?? string.Empty;
        var canViewSensitive = await permissionService.HasPermissionAsync(userId, Permissions.Tenants.ViewSensitiveData, ct);
        var canViewMembers = await permissionService.HasPermissionAsync(userId, Permissions.Tenants.ViewMembers, ct);
        var canViewUsage = await permissionService.HasPermissionAsync(userId, Permissions.Tenants.ViewUsage, ct);

        var query = context.Tenants
            .AsNoTracking()
            .Where(t => t.IsDeleted == request.DeletedOnly);

        if (request.HasBranchesOnly)
        {
            query = query.Where(t => !t.IsDeleted && context.Branches.Any(b => b.TenantId == t.Id && b.IsActive));
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(t =>
                t.Name.ToLower().Contains(term) ||
                t.Slug.ToLower().Contains(term) ||
                (canViewSensitive && (t.ContactEmail.ToLower().Contains(term) || t.ContactPhone.Contains(term))) ||
                (canViewMembers && context.TenantMembers.Any(m =>
                    m.TenantId == t.Id &&
                    m.Role == TenantRole.Owner &&
                    m.IsActive &&
                    m.User.FullName.ToLower().Contains(term))));
        }

        if (request.Status.HasValue)
        {
            query = query.Where(t => t.Status == request.Status.Value);
        }

        if (request.Category.HasValue)
        {
            query = query.Where(t => t.Category == request.Category.Value);
        }

        if (request.CreationSource.HasValue)
        {
            query = query.Where(t => t.CreationSource == request.CreationSource.Value);
        }

        if (request.NoSubscription)
        {
            query = query.Where(t => !context.TenantSubscriptions.Any(s => s.TenantId == t.Id));
        }
        else if (request.SubStatus.HasValue)
        {
            query = query.Where(t => context.TenantSubscriptions
                .Where(s => s.TenantId == t.Id)
                .OrderByDescending(s => s.StartDate)
                .ThenByDescending(s => s.CreatedAt)
                .Select(s => s.Status)
                .FirstOrDefault() == request.SubStatus.Value);
        }

        if (request.PlanId.HasValue)
        {
            query = query.Where(t => context.TenantSubscriptions
                .Where(s => s.TenantId == t.Id)
                .OrderByDescending(s => s.StartDate)
                .ThenByDescending(s => s.CreatedAt)
                .Select(s => s.PlanId)
                .FirstOrDefault() == request.PlanId.Value);
        }

        var totalCount = await query.CountAsync(ct);

        query = (request.SortBy?.Trim().ToLowerInvariant()) switch
        {
            "name" => request.SortDescending
                ? query.OrderByDescending(t => t.Name).ThenByDescending(t => t.Id)
                : query.OrderBy(t => t.Name).ThenBy(t => t.Id),
            "status" => request.SortDescending
                ? query.OrderByDescending(t => t.Status).ThenByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id)
                : query.OrderBy(t => t.Status).ThenBy(t => t.CreatedAt).ThenBy(t => t.Id),
            "planname" or "plan" => request.SortDescending
                ? query.OrderByDescending(t => context.TenantSubscriptions
                    .Where(s => s.TenantId == t.Id)
                    .OrderByDescending(s => s.StartDate)
                    .ThenByDescending(s => s.CreatedAt)
                    .Select(s => s.Plan.Name)
                    .FirstOrDefault()).ThenByDescending(t => t.Id)
                : query.OrderBy(t => context.TenantSubscriptions
                    .Where(s => s.TenantId == t.Id)
                    .OrderByDescending(s => s.StartDate)
                    .ThenByDescending(s => s.CreatedAt)
                    .Select(s => s.Plan.Name)
                    .FirstOrDefault()).ThenBy(t => t.Id),
            _ => request.SortDescending
                ? query.OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id)
                : query.OrderBy(t => t.CreatedAt).ThenBy(t => t.Id)
        };

        var skip = (request.PageNumber - 1) * request.PageSize;
        var pagedTenants = await query
            .Skip(skip)
            .Take(request.PageSize)
            .Select(t => new
            {
                t.Id,
                t.Name,
                t.Slug,
                t.LogoUrl,
                t.Category,
                t.CreationSource,
                t.ContactEmail,
                t.ContactPhone,
                t.Status,
                t.IsDeleted,
                t.DeletedAt,
                t.CreatedAt,
                t.ConcurrencyStamp
            })
            .ToListAsync(ct);

        if (pagedTenants.Count == 0)
        {
            return new PagedResult<TenantListItemDto>([], request.PageNumber, request.PageSize, totalCount);
        }

        var tenantIds = pagedTenants.Select(t => t.Id).ToList();

        var subsByTenant = await context.TenantSubscriptions
            .AsNoTracking()
            .Where(s => tenantIds.Contains(s.TenantId))
            .Select(s => new
            {
                s.TenantId,
                s.PlanId,
                PlanName = s.Plan.Name,
                s.AgreedPrice,
                s.Currency,
                s.BillingCycle,
                s.Status,
                s.StartDate,
                s.EndDate,
                s.AutoRenew,
                s.CreatedAt,
                s.ConcurrencyStamp
            })
            .ToListAsync(ct);

        var latestSubs = subsByTenant
            .GroupBy(s => s.TenantId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderByDescending(x => x.StartDate).ThenByDescending(x => x.CreatedAt).First());

        var memberRows = (canViewMembers || canViewUsage)
            ? await context.TenantMembers
                .AsNoTracking()
                .Where(m => tenantIds.Contains(m.TenantId))
                .Select(m => new
                {
                    m.TenantId,
                    m.Role,
                    m.IsActive,
                    m.JoinedAt,
                    m.User.FullName,
                    m.User.Email,
                    m.User.PhoneNumber
                })
                .ToListAsync(ct)
            : [];

        var membersByTenant = memberRows.GroupBy(m => m.TenantId).ToDictionary(g => g.Key, g => g.ToList());

        var branchesCountByTenant = canViewUsage
            ? await context.Branches
                .AsNoTracking()
                .Where(b => tenantIds.Contains(b.TenantId) && b.IsActive)
                .GroupBy(b => b.TenantId)
                .Select(g => new { TenantId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.TenantId, x => x.Count, ct)
            : new Dictionary<Guid, int>();

        var items = pagedTenants.Select(t =>
        {
            latestSubs.TryGetValue(t.Id, out var sub);
            membersByTenant.TryGetValue(t.Id, out var tMembers);

            var activeOwners = tMembers?
                .Where(m => m.Role == TenantRole.Owner && m.IsActive)
                .OrderBy(m => m.JoinedAt)
                .ToList();

            var fallbackOwners = (activeOwners == null || activeOwners.Count == 0)
                ? tMembers?.Where(m => m.Role == TenantRole.Owner).OrderBy(m => m.JoinedAt).ToList()
                : activeOwners;

            var primaryOwner = fallbackOwners?.FirstOrDefault();
            var additionalOwnersCount = fallbackOwners is { Count: > 1 } ? fallbackOwners.Count - 1 : 0;

            return new TenantListItemDto(
                Id: t.Id,
                Name: t.Name,
                Slug: t.Slug,
                LogoUrl: t.LogoUrl,
                Category: t.Category,
                CreationSource: t.CreationSource,
                ContactEmail: canViewSensitive ? t.ContactEmail : null,
                ContactPhone: canViewSensitive ? t.ContactPhone : null,
                Status: t.Status,
                IsDeleted: t.IsDeleted,
                DeletedAt: t.DeletedAt,
                CreatedAt: t.CreatedAt,
                OwnerName: canViewMembers ? primaryOwner?.FullName : null,
                AdditionalOwnersCount: canViewMembers ? additionalOwnersCount : 0,
                OwnerEmail: (canViewMembers && canViewSensitive) ? primaryOwner?.Email : null,
                OwnerPhone: (canViewMembers && canViewSensitive) ? primaryOwner?.PhoneNumber : null,
                BranchesCount: canViewUsage ? branchesCountByTenant.GetValueOrDefault(t.Id, 0) : null,
                MembersCount: canViewUsage ? (tMembers?.Count(m => m.IsActive) ?? 0) : null,
                PlanId: sub?.PlanId,
                PlanName: sub?.PlanName,
                PlanPrice: sub?.AgreedPrice,
                Currency: sub?.Currency,
                BillingCycle: sub?.BillingCycle,
                SubscriptionStatus: sub?.Status,
                SubscriptionStartDate: sub?.StartDate,
                SubscriptionEndDate: sub?.EndDate,
                AutoRenew: sub?.AutoRenew ?? false,
                ConcurrencyStamp: t.ConcurrencyStamp,
                SubscriptionConcurrencyStamp: sub?.ConcurrencyStamp);
        }).ToList();

        return new PagedResult<TenantListItemDto>(items, request.PageNumber, request.PageSize, totalCount);
    }
}
