using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Features.Commands.RevokeFeatureOverride;
using Taboor_Application.Features.Features.Commands.UpdateGlobalFeatureFlag;
using Taboor_Application.Features.Features.Commands.UpdatePlanEntitlements;
using Taboor_Application.Features.Features.Commands.UpsertFeatureOverride;
using Taboor_Application.Features.Features.DTOs;
using Taboor_Application.Features.Features.Queries.GetFeatureActivity;
using Taboor_Application.Features.Features.Queries.GetFeatureBranchesLookup;
using Taboor_Application.Features.Features.Queries.GetFeatureOverrides;
using Taboor_Application.Features.Features.Queries.GetFeaturesRegistry;
using Taboor_Application.Features.Features.Queries.GetFeaturesSummary;
using Taboor_Application.Features.Features.Queries.GetGlobalFeatureImpact;
using Taboor_Application.Features.Features.Queries.GetPlanEntitlements;
using Taboor_Application.Features.Features.Queries.GetTenantFeaturesOverview;
using Taboor_Domain.Entities;

namespace Taboor_API.Controllers;

public sealed record UpdateGlobalFeatureFlagRequest(
    bool IsEnabled,
    FeatureRestrictionMode RestrictionMode,
    string? Reason = null,
    DateTime? ExpiresAt = null,
    string? ExpectedConcurrencyStamp = null
);

public sealed record UpdatePlanEntitlementsRequest(
    IReadOnlyList<string> FeatureKeys,
    string? ExpectedConcurrencyStamp = null
);

public sealed record UpsertFeatureOverrideRequest(
    string FeatureKey,
    FeatureOverrideScope Scope,
    Guid TenantId,
    Guid? BranchId,
    FeatureOverrideState State,
    FeatureRestrictionMode RestrictionMode,
    string Reason,
    DateTime? ExpiresAt = null,
    string? ExpectedConcurrencyStamp = null
);

public sealed record RevokeFeatureOverrideRequest(
    string Reason,
    string? ExpectedConcurrencyStamp = null
);

[Route("api/platform/features")]
[ApiController]
[Authorize(Policy = Permissions.Features.View)]
public class FeaturesController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetRegistry(
        [FromQuery] string? search = null,
        [FromQuery] string? category = null,
        [FromQuery] FeatureLifecycleStatus? lifecycleStatus = null,
        [FromQuery] string? globalStatus = null,
        CancellationToken ct = default)
    {
        var items = await sender.Send(
            new GetFeaturesRegistryQuery(search, category, lifecycleStatus, globalStatus), ct);
        return Ok(ApiResponse<IReadOnlyList<FeatureRegistryItemDto>>.SuccessResponse(items));
    }

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(CancellationToken ct = default)
    {
        var summary = await sender.Send(new GetFeaturesSummaryQuery(), ct);
        return Ok(ApiResponse<FeatureSummaryDto>.SuccessResponse(summary));
    }

    [HttpGet("{featureKey}/impact")]
    [Authorize(Policy = Permissions.Features.ViewAffectedTenants)]
    public async Task<IActionResult> GetGlobalImpact(
        [FromRoute] string featureKey,
        CancellationToken ct = default)
    {
        var impact = await sender.Send(new GetGlobalFeatureImpactQuery(featureKey), ct);
        return Ok(ApiResponse<FeatureGlobalImpactDto>.SuccessResponse(impact));
    }

    [HttpPut("{featureKey}/global")]
    [Authorize(Policy = Permissions.Features.ManageGlobalFlags)]
    public async Task<IActionResult> UpdateGlobalFlag(
        [FromRoute] string featureKey,
        [FromBody] UpdateGlobalFeatureFlagRequest request,
        CancellationToken ct = default)
    {
        await sender.Send(new UpdateGlobalFeatureFlagCommand(
            featureKey,
            request.IsEnabled,
            request.RestrictionMode,
            request.Reason,
            request.ExpiresAt,
            request.ExpectedConcurrencyStamp), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Global feature configuration updated."));
    }

    [HttpGet("plans/{planId:int}")]
    public async Task<IActionResult> GetPlanEntitlements(
        [FromRoute] int planId,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetPlanEntitlementsQuery(planId), ct);
        return Ok(ApiResponse<PlanEntitlementsDto>.SuccessResponse(result));
    }

    [HttpPut("plans/{planId:int}")]
    [Authorize(Policy = Permissions.Features.ManagePlanEntitlements)]
    public async Task<IActionResult> UpdatePlanEntitlements(
        [FromRoute] int planId,
        [FromBody] UpdatePlanEntitlementsRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new UpdatePlanEntitlementsCommand(
            planId,
            request.FeatureKeys,
            request.ExpectedConcurrencyStamp), ct);
        return Ok(ApiResponse<PlanEntitlementsDto>.SuccessResponse(result, "Plan feature entitlements updated."));
    }

    [HttpGet("overrides")]
    public async Task<IActionResult> GetOverrides(
        [FromQuery] FeatureOverrideScope? scope = null,
        [FromQuery] Guid? tenantId = null,
        [FromQuery] Guid? branchId = null,
        [FromQuery] string? featureKey = null,
        [FromQuery] FeatureOverrideState? state = null,
        [FromQuery] bool activeOnly = true,
        [FromQuery] string? search = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetFeatureOverridesQuery(
            scope, tenantId, branchId, featureKey, state, activeOnly, search, pageNumber, pageSize), ct);
        return Ok(ApiResponse<PagedResult<FeatureOverrideDto>>.SuccessResponse(result));
    }

    [HttpPost("overrides")]
    public async Task<IActionResult> CreateOverride(
        [FromBody] UpsertFeatureOverrideRequest request,
        CancellationToken ct = default)
    {
        var policyResult = await HttpContext.RequestServices
            .GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(
                User,
                request.Scope == FeatureOverrideScope.Branch
                    ? Permissions.Features.ManageBranchOverrides
                    : Permissions.Features.ManageTenantOverrides);

        if (!policyResult.Succeeded)
        {
            return Forbid();
        }

        var id = await sender.Send(new UpsertFeatureOverrideCommand(
            null,
            request.FeatureKey,
            request.Scope,
            request.TenantId,
            request.BranchId,
            request.State,
            request.RestrictionMode,
            request.Reason,
            request.ExpiresAt,
            request.ExpectedConcurrencyStamp), ct);

        return Ok(ApiResponse<object>.SuccessResponse(new { id }, "Feature override saved."));
    }

    [HttpPut("overrides/{id:guid}")]
    public async Task<IActionResult> UpdateOverride(
        [FromRoute] Guid id,
        [FromBody] UpsertFeatureOverrideRequest request,
        CancellationToken ct = default)
    {
        var policyResult = await HttpContext.RequestServices
            .GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(
                User,
                request.Scope == FeatureOverrideScope.Branch
                    ? Permissions.Features.ManageBranchOverrides
                    : Permissions.Features.ManageTenantOverrides);

        if (!policyResult.Succeeded)
        {
            return Forbid();
        }

        var updatedId = await sender.Send(new UpsertFeatureOverrideCommand(
            id,
            request.FeatureKey,
            request.Scope,
            request.TenantId,
            request.BranchId,
            request.State,
            request.RestrictionMode,
            request.Reason,
            request.ExpiresAt,
            request.ExpectedConcurrencyStamp), ct);

        return Ok(ApiResponse<object>.SuccessResponse(new { id = updatedId }, "Feature override updated."));
    }

    [HttpPost("overrides/{id:guid}/revoke")]
    public async Task<IActionResult> RevokeOverride(
        [FromRoute] Guid id,
        [FromBody] RevokeFeatureOverrideRequest request,
        CancellationToken ct = default)
    {
        // Determine scope from DB before authorizing specific scope permission
        var existing = await HttpContext.RequestServices
            .GetRequiredService<Taboor_Application.Common.Interfaces.IApplicationDbContext>()
            .FeatureOverrides
            .FindAsync([id], ct);

        var requiredPolicy = existing?.Scope == FeatureOverrideScope.Branch
            ? Permissions.Features.ManageBranchOverrides
            : Permissions.Features.ManageTenantOverrides;

        var policyResult = await HttpContext.RequestServices
            .GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(User, requiredPolicy);

        if (!policyResult.Succeeded)
        {
            return Forbid();
        }

        await sender.Send(new RevokeFeatureOverrideCommand(id, request.Reason, request.ExpectedConcurrencyStamp), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Feature override revoked."));
    }

    [HttpGet("tenants/{tenantId:guid}/effective")]
    public async Task<IActionResult> GetTenantEffectiveFeatures(
        [FromRoute] Guid tenantId,
        [FromQuery] Guid? branchId = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetTenantFeaturesOverviewQuery(tenantId, branchId), ct);
        return Ok(ApiResponse<TenantFeaturesOverviewDto>.SuccessResponse(result));
    }

    [HttpGet("tenants/{tenantId:guid}/branches")]
    public async Task<IActionResult> GetTenantBranchesLookup(
        [FromRoute] Guid tenantId,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetFeatureBranchesLookupQuery(tenantId), ct);
        return Ok(ApiResponse<IReadOnlyList<FeatureBranchOptionDto>>.SuccessResponse(result));
    }

    [HttpGet("activity")]
    [Authorize(Policy = Permissions.Features.ViewActivity)]
    public async Task<IActionResult> GetActivity(
        [FromQuery] string? featureKey = null,
        [FromQuery] Guid? tenantId = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 15,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetFeatureActivityQuery(featureKey, tenantId, pageNumber, pageSize), ct);
        return Ok(ApiResponse<PagedResult<FeatureActivityDto>>.SuccessResponse(result));
    }
}
