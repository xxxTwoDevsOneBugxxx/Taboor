using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.ActivateTenant;

/// <summary>
/// Handler for ActivateTenantCommand.
/// </summary>
public class ActivateTenantCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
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

        if (tenant.Status == TenantStatus.Active)
        {
            return;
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

        await context.SaveChangesAsync(cancellationToken);
    }
}
