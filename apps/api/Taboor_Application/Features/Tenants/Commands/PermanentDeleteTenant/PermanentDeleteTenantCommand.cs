using System.Data;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.Features.Tenants.Queries.GetTenantPermanentDeleteEligibility;
using Taboor_Application.Resources;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.PermanentDeleteTenant;

public record PermanentDeleteTenantCommand(Guid Id, string ConfirmationText) : IRequest;

public class PermanentDeleteTenantValidator : AbstractValidator<PermanentDeleteTenantCommand>
{
    public PermanentDeleteTenantValidator()
    {
        RuleFor(x => x.Id).NotEmpty().WithMessage("Tenant ID is required.");
        RuleFor(x => x.ConfirmationText)
            .NotEmpty().WithMessage("Confirmation text matching the company name or slug is required.");
    }
}

public class PermanentDeleteTenantCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService,
    IStringLocalizer<SharedResources>? localizer = null)
    : IRequestHandler<PermanentDeleteTenantCommand>
{
    public async Task Handle(PermanentDeleteTenantCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            await TenantMembershipRules.LockTenantAsync(context, request.Id, ct);

            var tenant = await context.Tenants
                .FirstOrDefaultAsync(t => t.Id == request.Id, ct);

            if (tenant is null)
            {
                throw AppException.NotFound($"Tenant with ID {request.Id} was not found.");
            }

            var confirmation = request.ConfirmationText.Trim();
            if (!string.Equals(confirmation, tenant.Name, StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(confirmation, tenant.Slug, StringComparison.OrdinalIgnoreCase))
            {
                throw AppException.Validation("ConfirmationText", "Confirmation text must match the company name or slug.");
            }

            var eligibility = await TenantPermanentDeleteEvaluator.EvaluateAsync(context, tenant.Id, ct, localizer);
            if (!eligibility.CanPermanentlyDelete)
            {
                throw AppException.Conflict(string.Join(" ", eligibility.BlockingReasons));
            }

            var disposableMembers = await context.TenantMembers
                .Where(m => m.TenantId == tenant.Id)
                .ToListAsync(ct);
            if (disposableMembers.Count > 0)
            {
                context.TenantMembers.RemoveRange(disposableMembers);
            }

            var disposableInvites = await context.UserInvitations
                .Where(inv => inv.TenantId == tenant.Id)
                .ToListAsync(ct);
            if (disposableInvites.Count > 0)
            {
                context.UserInvitations.RemoveRange(disposableInvites);
            }

            var snapshot = new Dictionary<string, object?>
            {
                ["name"] = tenant.Name,
                ["slug"] = tenant.Slug,
                ["category"] = tenant.Category.ToString(),
                ["removedMembersCount"] = disposableMembers.Count,
                ["removedInvitationsCount"] = disposableInvites.Count
            };
            var tenantName = tenant.Name;
            var tenantId = tenant.Id;

            context.Tenants.Remove(tenant);
            await context.SaveChangesAsync(ct);

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "Tenant.PermanentlyDeleted",
                EntityType: "Tenant",
                EntityId: tenantId.ToString(),
                PreviousValues: snapshot,
                EventKey: HistoryEventKeys.TenantPermanentlyDeleted,
                ActionKey: HistoryActionKeys.Delete,
                ModuleKey: HistoryModuleKeys.Tenants,
                ResourceNameSnapshot: tenantName,
                Scope: HistoryScope.Platform,
                TenantId: tenantId), saveChanges: true, ct: ct);

            await transaction.CommitAsync(ct);
        }
        catch (AppException)
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(ct);
            throw AppException.Conflict("Company could not be permanently deleted because protected or concurrent records exist.");
        }
    }
}
