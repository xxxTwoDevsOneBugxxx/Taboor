using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.ServiceInterfaces;

namespace Taboor_Application.Features.Plans.Commands.DeletePlan;

public class DeletePlanCommandHandler(
    IApplicationDbContext context,
    IAuditLogService auditLogService)
    : IRequestHandler<DeletePlanCommand>
{
    public async Task Handle(DeletePlanCommand request, CancellationToken ct)
    {
        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            // Acquire exclusive row lock on Plan first to serialize against concurrent subscription creation
            await context.Plans
                .Where(p => p.Id == request.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.ConcurrencyStamp, p => p.ConcurrencyStamp), ct);

            var plan = await context.Plans
                .Include(p => p.Prices)
                .FirstOrDefaultAsync(p => p.Id == request.Id, ct);

            if (plan is null)
            {
                throw AppException.NotFound($"Plan with ID {request.Id} was not found.");
            }

            if (plan.IsActive)
            {
                throw AppException.Conflict("Deactivate this plan before deleting it.");
            }

            var hasSubscriptions = await context.TenantSubscriptions
                .AsNoTracking()
                .AnyAsync(s => s.PlanId == plan.Id, ct);

            var hasTermHistory = await context.TenantSubscriptionTermHistories
                .AsNoTracking()
                .AnyAsync(h => h.PlanId == plan.Id, ct);

            if (hasSubscriptions || hasTermHistory)
            {
                throw AppException.Conflict("This plan has subscription history and cannot be deleted.");
            }

            // Audit deleted plan metadata before removal (AuditLog has no restrictive FK on Plan)
            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "Plan.Deleted",
                EntityType: "Plan",
                EntityId: plan.Id.ToString(),
                ResourceNameSnapshot: plan.Name,
                PreviousValues: new Dictionary<string, object?>
                {
                    ["name"] = plan.Name,
                    ["description"] = plan.Description,
                    ["isActive"] = plan.IsActive,
                    ["limits"] = plan.GetLimits(),
                    ["prices"] = plan.Prices.Select(pp => new
                    {
                        billingCycle = pp.BillingCycle.ToString(),
                        pp.Amount,
                        pp.Currency,
                        pp.IsActive
                    }).ToList()
                }), saveChanges: false, ct: ct);

            if (plan.Prices.Count > 0)
            {
                context.PlanPrices.RemoveRange(plan.Prices);
            }

            context.Plans.Remove(plan);
            await context.SaveChangesAsync(ct);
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
            throw AppException.Conflict("This plan has subscription history and cannot be deleted.");
        }
    }
}
