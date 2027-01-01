using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Resources;

namespace Taboor_Application.Features.Tenants.Queries.GetTenantPermanentDeleteEligibility;

public record TenantPermanentDeleteEligibilityDto(
    Guid TenantId,
    string Name,
    string Slug,
    bool IsDeleted,
    bool CanPermanentlyDelete,
    IReadOnlyList<string> BlockingReasons,
    IReadOnlyList<string> ProtectedRecords,
    IReadOnlyList<string> DisposableRecords,
    int SubscriptionsCount,
    int TermHistoryCount,
    int BranchesCount,
    int ServicesCount,
    int MembersCount,
    int InvitationsCount
);

public record GetTenantPermanentDeleteEligibilityQuery(Guid TenantId)
    : IRequest<TenantPermanentDeleteEligibilityDto>;

public static class TenantPermanentDeleteEvaluator
{
    public static async Task<TenantPermanentDeleteEligibilityDto> EvaluateAsync(
        IApplicationDbContext context,
        Guid tenantId,
        CancellationToken ct,
        IStringLocalizer<SharedResources>? localizer = null)
    {
        var tenant = await context.Tenants
            .AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => new { t.Id, t.Name, t.Slug, t.IsDeleted })
            .FirstOrDefaultAsync(ct);

        if (tenant is null)
        {
            throw AppException.NotFound($"Tenant with ID ({tenantId}) was not found.");
        }

        var subscriptionsCount = await context.TenantSubscriptions
            .AsNoTracking()
            .CountAsync(s => s.TenantId == tenantId, ct);

        var termHistoryCount = await context.TenantSubscriptionTermHistories
            .AsNoTracking()
            .CountAsync(h => h.TenantId == tenantId, ct);

        var branchesCount = await context.Branches
            .AsNoTracking()
            .CountAsync(b => b.TenantId == tenantId, ct);

        var servicesCount = await context.Services
            .AsNoTracking()
            .CountAsync(s => s.TenantId == tenantId, ct);

        var membersCount = await context.TenantMembers
            .AsNoTracking()
            .CountAsync(m => m.TenantId == tenantId, ct);

        var invitationsCount = await context.UserInvitations
            .AsNoTracking()
            .CountAsync(inv => inv.TenantId == tenantId, ct);

        var blocking = new List<string>();
        var protectedRecords = new List<string>();
        var disposableRecords = new List<string>();

        if (!tenant.IsDeleted)
        {
            blocking.Add(localizer?["TenantPermanentDeleteMustSoftDelete"].Value
                ?? "Company must be soft-deleted before permanent deletion.");
        }

        if (subscriptionsCount > 0 || termHistoryCount > 0)
        {
            blocking.Add(localizer?["TenantPermanentDeleteCommercialBlocked"].Value
                ?? "Company has commercial subscription or term history records that must be retained.");
            protectedRecords.Add(localizer is not null
                ? localizer["TenantPermanentDeleteProtectedCommercial", subscriptionsCount, termHistoryCount].Value
                : $"Subscriptions ({subscriptionsCount}), Term History ({termHistoryCount})");
        }

        if (branchesCount > 0 || servicesCount > 0)
        {
            blocking.Add(localizer?["TenantPermanentDeleteOperationalBlocked"].Value
                ?? "Company has operational branches or services.");
            protectedRecords.Add(localizer is not null
                ? localizer["TenantPermanentDeleteProtectedOperational", branchesCount, servicesCount].Value
                : $"Branches ({branchesCount}), Services ({servicesCount})");
        }

        if (membersCount > 0)
        {
            disposableRecords.Add(localizer is not null
                ? localizer["TenantPermanentDeleteDisposableMembers", membersCount].Value
                : $"Tenant Memberships ({membersCount})");
        }

        if (invitationsCount > 0)
        {
            disposableRecords.Add(localizer is not null
                ? localizer["TenantPermanentDeleteDisposableInvitations", invitationsCount].Value
                : $"Tenant Invitations ({invitationsCount})");
        }

        return new TenantPermanentDeleteEligibilityDto(
            TenantId: tenant.Id,
            Name: tenant.Name,
            Slug: tenant.Slug,
            IsDeleted: tenant.IsDeleted,
            CanPermanentlyDelete: blocking.Count == 0,
            BlockingReasons: blocking,
            ProtectedRecords: protectedRecords,
            DisposableRecords: disposableRecords,
            SubscriptionsCount: subscriptionsCount,
            TermHistoryCount: termHistoryCount,
            BranchesCount: branchesCount,
            ServicesCount: servicesCount,
            MembersCount: membersCount,
            InvitationsCount: invitationsCount);
    }
}

public class GetTenantPermanentDeleteEligibilityQueryHandler(
    IApplicationDbContext context,
    IStringLocalizer<SharedResources>? localizer = null)
    : IRequestHandler<GetTenantPermanentDeleteEligibilityQuery, TenantPermanentDeleteEligibilityDto>
{
    public Task<TenantPermanentDeleteEligibilityDto> Handle(
        GetTenantPermanentDeleteEligibilityQuery request,
        CancellationToken ct)
        => TenantPermanentDeleteEvaluator.EvaluateAsync(context, request.TenantId, ct, localizer);
}
