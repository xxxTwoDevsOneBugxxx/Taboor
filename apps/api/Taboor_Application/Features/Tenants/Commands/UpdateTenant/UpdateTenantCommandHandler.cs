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
/// Applies profile updates via Tenant.UpdateProfile while keeping Slug immutable and enforcing optimistic concurrency.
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

        if (tenant.IsDeleted)
        {
            throw AppException.Conflict("Deleted companies cannot be edited. Restore the company first.");
        }

        if (!string.IsNullOrWhiteSpace(request.ConcurrencyStamp) &&
            !string.Equals(tenant.ConcurrencyStamp, request.ConcurrencyStamp.Trim(), StringComparison.Ordinal))
        {
            throw AppException.Conflict("This company was modified by another administrator. Please reload and try again.");
        }

        var prevName = tenant.Name;
        var prevCategory = tenant.Category;
        var prevEmail = tenant.ContactEmail;
        var prevPhone = tenant.ContactPhone;
        var prevLogo = tenant.LogoUrl;
        var prevDesc = tenant.Description;
        var prevAddress = tenant.HeadquartersAddress;
        var prevWebsite = tenant.WebsiteUrl;

        var targetDescription = request.Description ?? tenant.Description;
        var targetAddress = request.HeadquartersAddress ?? tenant.HeadquartersAddress;
        var targetWebsite = request.WebsiteUrl ?? tenant.WebsiteUrl;

        tenant.UpdateProfile(
            request.Name,
            request.ContactEmail,
            request.ContactPhone,
            request.LogoUrl,
            request.Category,
            targetDescription,
            targetAddress,
            targetWebsite);

        var prevValues = new Dictionary<string, object?>();
        var nextValues = new Dictionary<string, object?>();

        void Track(string key, object? before, object? after)
        {
            if (!Equals(before, after))
            {
                prevValues[key] = before;
                nextValues[key] = after;
            }
        }

        Track("name", prevName, tenant.Name);
        Track("category", prevCategory.ToString(), tenant.Category.ToString());
        Track("contactEmail", prevEmail, tenant.ContactEmail);
        Track("contactPhone", prevPhone, tenant.ContactPhone);
        Track("logoUrl", prevLogo, tenant.LogoUrl);
        Track("description", prevDesc, tenant.Description);
        Track("headquartersAddress", prevAddress, tenant.HeadquartersAddress);
        Track("websiteUrl", prevWebsite, tenant.WebsiteUrl);

        if (nextValues.Count == 0)
        {
            return;
        }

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

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Conflict("This company was modified by another administrator. Please reload and try again.");
        }
    }
}
