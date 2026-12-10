using System.Data;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Features.Registry;
using Taboor_Application.Features.Plans.Common;
using Taboor_Application.Features.Plans.DTOs;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Plans.Commands.CreatePlan;

public class CreatePlanCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IAuditLogService auditLogService,
    IFeatureRegistry featureRegistry)
    : IRequestHandler<CreatePlanCommand, PlanDto>
{
    public async Task<PlanDto> Handle(CreatePlanCommand request, CancellationToken ct)
    {
        var userId = currentUserService.UserId
            ?? throw AppException.Unauthorized("Authentication is required.");

        var effectivePermissions = await permissionService.GetEffectivePermissionsAsync(userId, ct);

        if (!effectivePermissions.Contains(Permissions.Plans.ManagePricing))
        {
            throw AppException.Forbidden("You do not have permission to configure plan pricing.");
        }

        if (!effectivePermissions.Contains(Permissions.Plans.ManageLimits))
        {
            throw AppException.Forbidden("You do not have permission to configure plan resource limits.");
        }

        if (request.IsActive && !effectivePermissions.Contains(Permissions.Plans.Activate))
        {
            throw AppException.Forbidden("You do not have permission to activate a plan upon creation.");
        }

        IReadOnlyList<string> featureKeysToAssign;
        if (request.FeatureKeys is not null)
        {
            if (!effectivePermissions.Contains(Permissions.Features.ManagePlanEntitlements))
            {
                throw AppException.Forbidden("You do not have permission to configure plan feature entitlements.");
            }

            var normalized = request.FeatureKeys
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Select(k => featureRegistry.FindByKey(k)?.Key ?? k.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var errors = featureRegistry.ValidatePlanEntitlements(normalized);
            if (errors.Count > 0)
            {
                throw AppException.Conflict(string.Join(" ", errors));
            }

            featureKeysToAssign = normalized;
        }
        else
        {
            featureKeysToAssign = FeatureKeys.MigrationAvailableDefaults;
        }

        var normalizedName = request.Name.Trim().ToLower();

        await using var transaction = await context.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var nameExists = await context.Plans
                .AnyAsync(p => p.Name.ToLower() == normalizedName, ct);

            if (nameExists)
            {
                throw AppException.Conflict("A plan with this name already exists.");
            }

            var limits = PlanMappingAndValidationHelper.ToDomainLimits(request.Limits);
            var plan = Plan.Create(request.Name, request.Description, limits, isActive: false);

            foreach (var priceInput in request.Prices)
            {
                plan.AddPrice(priceInput.BillingCycle, priceInput.Amount, priceInput.Currency, priceInput.IsActive);
            }

            if (request.IsActive)
            {
                if (!plan.Prices.Any(p => p.IsActive))
                {
                    throw AppException.Conflict("An active plan must have at least one active pricing option.");
                }
                plan.Activate();
            }

            context.Plans.Add(plan);
            await context.SaveChangesAsync(ct);

            foreach (var fKey in featureKeysToAssign)
            {
                context.PlanFeatureEntitlements.Add(
                    PlanFeatureEntitlement.Create(plan.Id, fKey, userId));
            }

            if (featureKeysToAssign.Count > 0)
            {
                await context.SaveChangesAsync(ct);
            }

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: "Plan.Created",
                EntityType: "Plan",
                EntityId: plan.Id.ToString(),
                ResourceNameSnapshot: plan.Name,
                NewValues: new Dictionary<string, object?>
                {
                    ["name"] = plan.Name,
                    ["description"] = plan.Description,
                    ["isActive"] = plan.IsActive,
                    ["limits"] = limits,
                    ["prices"] = plan.Prices.Select(pp => new
                    {
                        billingCycle = pp.BillingCycle.ToString(),
                        pp.Amount,
                        pp.Currency,
                        pp.IsActive
                    }).ToList()
                }), saveChanges: true, ct: ct);

            await transaction.CommitAsync(ct);

            var canViewSubscribers = effectivePermissions.Contains(Permissions.Plans.ViewSubscribers);
            return PlanMappingAndValidationHelper.ToDto(
                plan,
                canViewSubscribers ? 0 : null,
                canViewSubscribers ? 0 : null,
                canViewSubscribers ? 0 : null);
        }
        catch (AppException)
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(ct);
            throw AppException.Conflict("A plan with this name or pricing configuration already exists.");
        }
    }
}
