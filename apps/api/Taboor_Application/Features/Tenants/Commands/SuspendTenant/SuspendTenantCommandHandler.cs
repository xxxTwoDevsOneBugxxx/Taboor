using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.SuspendTenant;

/// <summary>
/// Handler for SuspendTenantCommand.
/// </summary>
public class SuspendTenantCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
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

        if (tenant.Status == TenantStatus.Suspended)
        {
            return;
        }

        var prevStatus = tenant.Status.ToString();
        tenant.Suspend();

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Tenant.Suspended",
            EntityType: "Tenant",
            EntityId: tenant.Id.ToString(),
            PreviousValues: new Dictionary<string, object?> { ["status"] = prevStatus },
            NewValues: new Dictionary<string, object?> { ["status"] = tenant.Status.ToString() },
            EventKey: HistoryEventKeys.TenantSuspended,
            ActionKey: HistoryActionKeys.Suspend,
            ModuleKey: HistoryModuleKeys.Tenants,
            ResourceNameSnapshot: tenant.Name,
            Scope: HistoryScope.Platform,
            TenantId: tenant.Id), saveChanges: false, ct: cancellationToken);

        await context.SaveChangesAsync(cancellationToken);
    }
}
