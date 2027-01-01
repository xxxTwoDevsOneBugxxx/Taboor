using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Plans.Commands.ActivatePlan;

public class ActivatePlanCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
    : IRequestHandler<ActivatePlanCommand>
{
    public async Task Handle(ActivatePlanCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var plan = await context.Plans
                .Include(p => p.Prices)
                .FirstOrDefaultAsync(p => p.Id == request.Id, ct);

            if (plan is null)
            {
                throw AppException.NotFound($"Plan with ID {request.Id} was not found.");
            }

            if (!plan.Prices.Any(pp => pp.IsActive))
            {
                throw AppException.Conflict("An active plan must have at least one active pricing option.");
            }

            // Idempotent: skip SaveChanges & AuditLog if already active
            if (!plan.Activate())
            {
                await transaction.CommitAsync(ct);
                return;
            }

            await context.SaveChangesAsync(ct);

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "Plan.Activated",
                EntityType: "Plan",
                EntityId: plan.Id.ToString(),
                ResourceNameSnapshot: plan.Name,
                PreviousValues: new Dictionary<string, object?> { ["isActive"] = false },
                NewValues: new Dictionary<string, object?> { ["isActive"] = true, ["name"] = plan.Name }), saveChanges: true, ct: ct);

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
