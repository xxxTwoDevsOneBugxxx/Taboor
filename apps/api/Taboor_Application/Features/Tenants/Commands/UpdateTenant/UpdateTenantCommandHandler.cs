using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.UpdateTenant;

/// <summary>
/// Handler for UpdateTenantCommand.
/// Applies profile updates via Tenant.UpdateProfile while keeping Slug immutable.
/// </summary>
public class UpdateTenantCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
    : IRequestHandler<UpdateTenantCommand>
{
    public async Task Handle(UpdateTenantCommand request, CancellationToken ct)
    {
        var tenant = await context.Tenants
            .FirstOrDefaultAsync(t => t.Id == request.Id, ct);

        if (tenant is null)
        {
            throw AppException.NotFound($"Tenant with ID ({request.Id}) was not found.");
        }

        var prevName = tenant.Name;
        var prevEmail = tenant.ContactEmail;
        var prevPhone = tenant.ContactPhone;

        tenant.UpdateProfile(
            request.Name,
            request.ContactEmail,
            request.ContactPhone,
            request.LogoUrl);

        var prevValues = new Dictionary<string, object?>();
        var nextValues = new Dictionary<string, object?>();
        if (!string.Equals(prevName, tenant.Name, StringComparison.Ordinal))
        {
            prevValues["name"] = prevName;
            nextValues["name"] = tenant.Name;
        }
        if (!string.Equals(prevEmail, tenant.ContactEmail, StringComparison.Ordinal))
        {
            prevValues["contactEmail"] = prevEmail;
            nextValues["contactEmail"] = tenant.ContactEmail;
        }
        if (!string.Equals(prevPhone, tenant.ContactPhone, StringComparison.Ordinal))
        {
            prevValues["contactPhone"] = prevPhone;
            nextValues["contactPhone"] = tenant.ContactPhone;
        }

        if (nextValues.Count > 0)
        {
            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "Tenant.Updated",
                EntityType: "Tenant",
                EntityId: tenant.Id.ToString(),
                PreviousValues: prevValues,
                NewValues: nextValues,
                EventKey: HistoryEventKeys.TenantUpdated,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Tenants,
                ResourceNameSnapshot: tenant.Name,
                Scope: HistoryScope.Platform,
                TenantId: tenant.Id), saveChanges: false, ct: ct);
        }

        await context.SaveChangesAsync(ct);
    }
}
