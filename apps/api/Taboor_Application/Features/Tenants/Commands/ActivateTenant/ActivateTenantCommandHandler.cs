using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.ActivateTenant;

/// <summary>
/// Handler for ActivateTenantCommand.
/// </summary>
public class ActivateTenantCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService,
    IFeatureCacheService featureCache)
    : IRequestHandler<ActivateTenantCommand>
{
    public async Task Handle(ActivateTenantCommand request, CancellationToken cancellationToken)
    {
        var tenant = await context.Tenants
            .FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);

        if (tenant == null)
        {
            throw AppException.NotFound($"Tenant with ID {request.Id} was not found.");
        }

        if (tenant.IsDeleted)
        {
            throw AppException.Conflict("Deleted companies cannot be activated. Restore the company first.");
        }

        if (tenant.Status == TenantStatus.Active)
        {
            return;
        }

        var now = DateTime.UtcNow;
        var hasEligibleActiveOwner = await context.TenantMembers
            .AsNoTracking()
            .AnyAsync(m =>
                m.TenantId == tenant.Id
                && m.IsActive
                && m.Role == TenantRole.Owner
                && !m.User.IsDeleted
                && (!m.User.IsBlocked || (m.User.BlockedUntil.HasValue && m.User.BlockedUntil <= now))
                && m.User.IsActivated,
                cancellationToken);

        if (!hasEligibleActiveOwner)
        {
            throw AppException.Conflict("Cannot activate a company without at least one active, eligible owner.");
        }

        if (tenant.Status == TenantStatus.Pending)
        {
            var hasValidSubscription = await context.TenantSubscriptions
                .AsNoTracking()
                .AnyAsync(s => s.TenantId == tenant.Id
                    && ((s.Status == SubscriptionStatus.Active && s.EndDate >= now)
                        || (s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt.HasValue && s.TrialEndsAt.Value >= now)),
                    cancellationToken);

            if (!hasValidSubscription)
            {
                throw AppException.Conflict("Cannot activate a pending company without an active or trialing subscription.");
            }
        }

        var prevStatus = tenant.Status.ToString();
        tenant.Activate();

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Tenant.Activated",
            EntityType: "Tenant",
            EntityId: tenant.Id.ToString(),
            PreviousValues: new Dictionary<string, object?> { ["status"] = prevStatus },
            NewValues: new Dictionary<string, object?> { ["status"] = tenant.Status.ToString() },
            EventKey: HistoryEventKeys.TenantActivated,
            ActionKey: HistoryActionKeys.Activate,
            ModuleKey: HistoryModuleKeys.Tenants,
            ResourceNameSnapshot: tenant.Name,
            Scope: HistoryScope.Platform,
            TenantId: tenant.Id), saveChanges: false, ct: cancellationToken);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
            await featureCache.BumpTenantVersionAsync(tenant.Id, cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Conflict("This company was modified concurrently. Please reload and try again.");
        }
    }
}
