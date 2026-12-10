using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Features.Common;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.SuspendTenant;

/// <summary>
/// Handler for SuspendTenantCommand.
/// Records the mandatory suspension reason, administrator, UTC timestamp, and audit log without revoking unrelated global user sessions.
/// </summary>
public class SuspendTenantCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService,
    IFeatureCacheService featureCache)
    : IRequestHandler<SuspendTenantCommand>
{
    public async Task Handle(SuspendTenantCommand request, CancellationToken cancellationToken)
    {
        var tenant = await context.Tenants
            .FirstOrDefaultAsync(t => t.Id == request.Id, cancellationToken);

        if (tenant == null)
        {
            throw AppException.NotFound($"Tenant with ID {request.Id} was not found.");
        }

        if (tenant.IsDeleted)
        {
            throw AppException.Conflict("Deleted companies cannot be suspended.");
        }

        if (tenant.Status == TenantStatus.Suspended)
        {
            return;
        }

        var prevStatus = tenant.Status.ToString();
        var trimmedReason = request.Reason?.Trim() ?? string.Empty;
        tenant.Suspend(trimmedReason, currentUserService.UserId);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Tenant.Suspended",
            EntityType: "Tenant",
            EntityId: tenant.Id.ToString(),
            PreviousValues: new Dictionary<string, object?> { ["status"] = prevStatus },
            NewValues: new Dictionary<string, object?>
            {
                ["status"] = tenant.Status.ToString(),
                ["suspensionReason"] = tenant.SuspensionReason
            },
            Reason: tenant.SuspensionReason,
            EventKey: HistoryEventKeys.TenantSuspended,
            ActionKey: HistoryActionKeys.Suspend,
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
