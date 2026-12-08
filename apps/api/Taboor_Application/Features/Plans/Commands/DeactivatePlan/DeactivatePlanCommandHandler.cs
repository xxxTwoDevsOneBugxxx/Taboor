using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Plans.Commands.DeactivatePlan;

public class DeactivatePlanCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
    : IRequestHandler<DeactivatePlanCommand>
{
    public async Task Handle(DeactivatePlanCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            // Lock Plan row to serialize against concurrent CreateTenant / ChangeTenantPlan
            await context.Plans
                .Where(p => p.Id == request.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.ConcurrencyStamp, p => p.ConcurrencyStamp), ct);

            var plan = await context.Plans
                .FirstOrDefaultAsync(p => p.Id == request.Id, ct);

            if (plan is null)
            {
                throw AppException.NotFound($"Plan with ID {request.Id} was not found.");
            }

            // Idempotent: skip SaveChanges & AuditLog if already inactive
            if (!plan.Deactivate())
            {
                await transaction.CommitAsync(ct);
                return;
            }

            await context.SaveChangesAsync(ct);

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "Plan.Deactivated",
                EntityType: "Plan",
                EntityId: plan.Id.ToString(),
                ResourceNameSnapshot: plan.Name,
                PreviousValues: new Dictionary<string, object?> { ["isActive"] = true },
                NewValues: new Dictionary<string, object?> { ["isActive"] = false, ["name"] = plan.Name }), saveChanges: true, ct: ct);

            await transaction.CommitAsync(ct);
        }
        catch (AppException)
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct);
            throw AppException.Conflict("This plan was modified concurrently. Please reload and try again.");
        }
    }
}
