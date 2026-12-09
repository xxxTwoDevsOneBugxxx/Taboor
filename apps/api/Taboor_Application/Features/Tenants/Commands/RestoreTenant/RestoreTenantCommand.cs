using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.RestoreTenant;

public record RestoreTenantCommand(Guid Id) : IRequest;

public class RestoreTenantValidator : AbstractValidator<RestoreTenantCommand>
{
    public RestoreTenantValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithMessage("Tenant ID is required.");
    }
}

public class RestoreTenantCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
    : IRequestHandler<RestoreTenantCommand>
{
    public async Task Handle(RestoreTenantCommand request, CancellationToken ct)
    {
        var tenant = await context.Tenants
            .FirstOrDefaultAsync(t => t.Id == request.Id, ct);

        if (tenant is null)
        {
            throw AppException.NotFound($"Tenant with ID {request.Id} was not found.");
        }

        if (!tenant.IsDeleted)
        {
            return;
        }

        var prevDeletedAt = tenant.DeletedAt;
        tenant.Restore();

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Tenant.Restored",
            EntityType: "Tenant",
            EntityId: tenant.Id.ToString(),
            PreviousValues: new Dictionary<string, object?>
            {
                ["isDeleted"] = true,
                ["deletedAt"] = prevDeletedAt
            },
            NewValues: new Dictionary<string, object?>
            {
                ["isDeleted"] = false,
                ["status"] = tenant.Status.ToString()
            },
            EventKey: HistoryEventKeys.TenantRestored,
            ActionKey: HistoryActionKeys.Restore,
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
            throw AppException.Conflict("This company was modified concurrently. Please reload and try again.");
        }
    }
}
