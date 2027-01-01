using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.SoftDeleteTenant;

public record SoftDeleteTenantCommand(Guid Id, string? Reason = null) : IRequest;

public class SoftDeleteTenantValidator : AbstractValidator<SoftDeleteTenantCommand>
{
    public SoftDeleteTenantValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithMessage("Tenant ID is required.");
        RuleFor(x => x.Reason)
            .MaximumLength(500).WithMessage("Deletion reason must not exceed 500 characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.Reason));
    }
}

public class SoftDeleteTenantCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<SoftDeleteTenantCommand>
{
    public async Task Handle(SoftDeleteTenantCommand request, CancellationToken ct)
    {
        var tenant = await context.Tenants
            .FirstOrDefaultAsync(t => t.Id == request.Id, ct);

        if (tenant is null)
        {
            throw AppException.NotFound($"Tenant with ID {request.Id} was not found.");
        }

        if (tenant.IsDeleted)
        {
            return;
        }

        var prevStatus = tenant.Status.ToString();
        tenant.SoftDelete(currentUserService.UserId, request.Reason);

        await auditLogService.WriteAsync(new AuditLogEntry(
            Action: "Tenant.Deleted",
            EntityType: "Tenant",
            EntityId: tenant.Id.ToString(),
            PreviousValues: new Dictionary<string, object?>
            {
                ["isDeleted"] = false,
                ["status"] = prevStatus
            },
            NewValues: new Dictionary<string, object?>
            {
                ["isDeleted"] = true,
                ["deletionReason"] = tenant.DeletionReason
            },
            Reason: tenant.DeletionReason,
            EventKey: HistoryEventKeys.TenantDeleted,
            ActionKey: HistoryActionKeys.Delete,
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
