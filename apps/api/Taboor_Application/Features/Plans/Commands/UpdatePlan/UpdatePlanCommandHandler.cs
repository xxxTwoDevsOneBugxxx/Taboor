using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Plans.Common;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Plans.Commands.UpdatePlan;

public class UpdatePlanCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService)
    : IRequestHandler<UpdatePlanCommand, PlanDto>
{
    public async Task<PlanDto> Handle(UpdatePlanCommand request, CancellationToken ct)
    {
        var userId = currentUserService.UserId
            ?? throw AppException.Unauthorized("Authentication is required.");

        var effectivePermissions = await permissionService.GetEffectivePermissionsAsync(userId, ct);

        if (request.Prices is not null && !effectivePermissions.Contains(Permissions.Plans.ManagePricing))
        {
            throw AppException.Forbidden("You do not have permission to modify plan pricing.");
        }

        if (request.Limits is not null && !effectivePermissions.Contains(Permissions.Plans.ManageLimits))
        {
            throw AppException.Forbidden("You do not have permission to modify plan resource limits.");
        }

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            // Acquire exclusive row lock on Plan first to serialize against CreateTenant / ChangeTenantPlan / DeletePlan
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

            if (!string.IsNullOrWhiteSpace(request.ConcurrencyStamp) &&
                !string.Equals(request.ConcurrencyStamp.Trim(), plan.ConcurrencyStamp, StringComparison.Ordinal))
            {
                throw AppException.Conflict("This plan was modified by another administrator. Please reload and try again.");
            }

            var normalizedName = request.Name.Trim().ToLower();
            var nameExists = await context.Plans
                .AnyAsync(p => p.Id != request.Id && p.Name.ToLower() == normalizedName, ct);

            if (nameExists)
            {
                throw AppException.Conflict("A plan with this name already exists.");
            }

            var prevMetadata = new { plan.Name, plan.Description };
            var prevLimits = plan.GetLimits();
            var prevPrices = plan.Prices.Select(pp => new
            {
                pp.Id,
                billingCycle = pp.BillingCycle.ToString(),
                pp.Amount,
                pp.Currency,
                pp.IsActive
            }).ToList();

            var metadataChanged = !string.Equals(plan.Name, request.Name.Trim(), StringComparison.Ordinal) ||
                !string.Equals(plan.Description, string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(), StringComparison.Ordinal);

            plan.UpdateMetadata(request.Name, request.Description);

            bool limitsChanged = false;
            if (request.Limits is not null)
            {
                var nextLimits = PlanMappingAndValidationHelper.ToDomainLimits(request.Limits);
                limitsChanged = nextLimits != prevLimits;
                if (limitsChanged)
                {
                    plan.UpdateLimits(nextLimits);
                }
            }

            bool pricingChanged = false;
            if (request.Prices is not null)
            {
                var incomingKeys = new HashSet<(BillingCycle, string)>();

                foreach (var priceInput in request.Prices)
                {
                    var normalizedCurrency = PlanPrice.NormalizeCurrency(priceInput.Currency);
                    incomingKeys.Add((priceInput.BillingCycle, normalizedCurrency));

                    var existingPrice = plan.Prices.FirstOrDefault(
                        pp => pp.BillingCycle == priceInput.BillingCycle && pp.Currency == normalizedCurrency);

                    if (existingPrice is not null)
                    {
                        var roundedAmount = decimal.Round(priceInput.Amount, 2, MidpointRounding.AwayFromZero);
                        if (existingPrice.Amount != roundedAmount || existingPrice.IsActive != priceInput.IsActive)
                        {
                            existingPrice.Update(priceInput.Amount, priceInput.IsActive);
                            pricingChanged = true;
                        }
                    }
                    else
                    {
                        var added = plan.AddPrice(priceInput.BillingCycle, priceInput.Amount, normalizedCurrency, priceInput.IsActive);
                        context.PlanPrices.Add(added);
                        pricingChanged = true;
                    }
                }

                // Never destructively remove omitted prices; deactivate if active
                foreach (var existing in plan.Prices)
                {
                    if (!incomingKeys.Contains((existing.BillingCycle, existing.Currency)) && existing.IsActive)
                    {
                        existing.Deactivate();
                        pricingChanged = true;
                    }
                }

                if (plan.IsActive && !plan.Prices.Any(pp => pp.IsActive))
                {
                    throw AppException.Conflict("An active plan must have at least one active pricing option.");
                }

                if (pricingChanged)
                {
                    plan.Touch();
                }
            }

            await context.SaveChangesAsync(ct);

            if (metadataChanged)
            {
                await auditLogService.WriteAsync(new AuditLogEntry(
                    Action: "Plan.Updated",
                    EntityType: "Plan",
                    EntityId: plan.Id.ToString(),
                    ResourceNameSnapshot: plan.Name,
                    PreviousValues: new Dictionary<string, object?>
                    {
                        ["name"] = prevMetadata.Name,
                        ["description"] = prevMetadata.Description
                    },
                    NewValues: new Dictionary<string, object?>
                    {
                        ["name"] = plan.Name,
                        ["description"] = plan.Description
                    }), saveChanges: false, ct: ct);
            }

            if (pricingChanged)
            {
                await auditLogService.WriteAsync(new AuditLogEntry(
                    Action: "Plan.PricingUpdated",
                    EntityType: "Plan",
                    EntityId: plan.Id.ToString(),
                    ResourceNameSnapshot: plan.Name,
                    PreviousValues: new Dictionary<string, object?> { ["prices"] = prevPrices },
                    NewValues: new Dictionary<string, object?>
                    {
                        ["prices"] = plan.Prices.Select(pp => new
                        {
                            pp.Id,
                            billingCycle = pp.BillingCycle.ToString(),
                            pp.Amount,
                            pp.Currency,
                            pp.IsActive
                        }).ToList()
                    }), saveChanges: false, ct: ct);
            }

            if (limitsChanged)
            {
                await auditLogService.WriteAsync(new AuditLogEntry(
                    Action: "Plan.LimitsUpdated",
                    EntityType: "Plan",
                    EntityId: plan.Id.ToString(),
                    ResourceNameSnapshot: plan.Name,
                    PreviousValues: new Dictionary<string, object?> { ["limits"] = prevLimits },
                    NewValues: new Dictionary<string, object?> { ["limits"] = plan.GetLimits() }), saveChanges: false, ct: ct);
            }

            if (metadataChanged || pricingChanged || limitsChanged)
            {
                await context.SaveChangesAsync(ct);
            }

            await transaction.CommitAsync(ct);

            var canViewSubscribers = effectivePermissions.Contains(Permissions.Plans.ViewSubscribers);
            if (!canViewSubscribers)
            {
                return PlanMappingAndValidationHelper.ToDto(plan);
            }

            var now = DateTime.UtcNow;
            var subStats = await context.TenantSubscriptions
                .AsNoTracking()
                .Where(s => s.PlanId == plan.Id)
                .GroupBy(_ => 1)
                .Select(g => new
                {
                    Total = g.Count(),
                    Active = g.Where(s => s.Status == SubscriptionStatus.Active && s.EndDate >= now).Select(s => s.TenantId).Distinct().Count(),
                    Trialing = g.Where(s => s.Status == SubscriptionStatus.Trialing && s.TrialEndsAt.HasValue && s.TrialEndsAt.Value >= now).Select(s => s.TenantId).Distinct().Count()
                })
                .FirstOrDefaultAsync(ct);

            return PlanMappingAndValidationHelper.ToDto(
                plan,
                subStats?.Active ?? 0,
                subStats?.Trialing ?? 0,
                subStats?.Total ?? 0);
        }
        catch (AppException)
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct);
            throw AppException.Conflict("This plan was modified concurrently by another administrator. Please reload and try again.");
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(ct);
            throw AppException.Conflict("A plan with this name or pricing configuration already exists.");
        }
    }
}
