using System.Net;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Subscriptions.Commands.ConvertTrial;
using Taboor_Application.Features.Subscriptions.Commands.ExtendTrial;
using Taboor_Application.Features.Subscriptions.Commands.UndoScheduledCancellation;
using Taboor_Application.Features.Subscriptions.DTOs;
using Taboor_Application.Features.Subscriptions.Queries.GetPlanChangeEligibility;
using Taboor_Application.Features.Subscriptions.Queries.GetSubscriptionActivity;
using Taboor_Application.Features.Subscriptions.Queries.GetSubscriptionById;
using Taboor_Application.Features.Subscriptions.Queries.GetSubscriptionFilterMetadata;
using Taboor_Application.Features.Subscriptions.Queries.GetSubscriptions;
using Taboor_Application.Features.Subscriptions.Queries.GetSubscriptionsSummary;
using Taboor_Application.Features.Subscriptions.Queries.GetSubscriptionTermHistory;
using Taboor_Application.Features.Subscriptions.Queries.GetSubscriptionUsage;
using Taboor_Application.Features.Tenants.Commands.AssignTenantSubscription;
using Taboor_Application.Features.Tenants.Commands.CancelTenantSubscription;
using Taboor_Application.Features.Tenants.Commands.ChangeTenantPlan;
using Taboor_Application.Features.Tenants.Commands.RenewTenantSubscription;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Application.Features.Tenants.Requests;
using Taboor_Domain.Entities;

namespace Taboor_API.Controllers;

public record CreatePlatformSubscriptionRequest(
    Guid TenantId,
    int PlanId,
    bool IsTrial = true,
    int? TrialDays = 14,
    BillingCycle? BillingCycle = null,
    Guid? PlanPriceId = null
);

public record ExtendTrialRequest(int AdditionalDays, string Reason);

public record ConvertTrialRequest(
    int? PlanId = null,
    Guid? PlanPriceId = null,
    BillingCycle? BillingCycle = null,
    bool AutoRenew = true
);

public record UndoCancellationRequest(bool? RestoreAutoRenew = null);

[Route("api/platform/subscriptions")]
[ApiController]
[Authorize]
public class SubscriptionsController(ISender sender) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = Permissions.Subscriptions.View)]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search = null,
        [FromQuery] SubscriptionStatus? status = null,
        [FromQuery] int? planId = null,
        [FromQuery] BillingCycle? billingCycle = null,
        [FromQuery] bool? autoRenew = null,
        [FromQuery] bool? cancelAtPeriodEnd = null,
        [FromQuery] bool? expiringSoon = null,
        [FromQuery] string? expirationPreset = null,
        [FromQuery] DateTime? expirationFrom = null,
        [FromQuery] DateTime? expirationTo = null,
        [FromQuery] Guid? tenantId = null,
        [FromQuery] string? sortBy = null,
        [FromQuery] string? sortDirection = "desc",
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetSubscriptionsQuery(
            search,
            status,
            planId,
            billingCycle,
            autoRenew,
            cancelAtPeriodEnd,
            expiringSoon,
            expirationPreset,
            expirationFrom,
            expirationTo,
            tenantId,
            sortBy,
            sortDirection,
            pageNumber,
            pageSize), ct);

        return Ok(ApiResponse<PagedResult<PlatformSubscriptionListItemDto>>.SuccessResponse(result));
    }

    [HttpGet("summary")]
    [Authorize(Policy = Permissions.Subscriptions.View)]
    public async Task<IActionResult> GetSummary(CancellationToken ct = default)
    {
        var summary = await sender.Send(new GetSubscriptionsSummaryQuery(), ct);
        return Ok(ApiResponse<PlatformSubscriptionsSummaryDto>.SuccessResponse(summary));
    }

    [HttpGet("filter-metadata")]
    [Authorize(Policy = Permissions.Subscriptions.View)]
    public async Task<IActionResult> GetFilterMetadata(CancellationToken ct = default)
    {
        var metadata = await sender.Send(new GetSubscriptionFilterMetadataQuery(), ct);
        return Ok(ApiResponse<SubscriptionFilterMetadataDto>.SuccessResponse(metadata));
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = Permissions.Subscriptions.View)]
    public async Task<IActionResult> GetById([FromRoute] Guid id, CancellationToken ct = default)
    {
        var detail = await sender.Send(new GetSubscriptionByIdQuery(id), ct);
        return Ok(ApiResponse<PlatformSubscriptionDetailDto>.SuccessResponse(detail));
    }

    [HttpGet("{id:guid}/history")]
    [Authorize(Policy = Permissions.Subscriptions.ViewHistory)]
    public async Task<IActionResult> GetTermHistory([FromRoute] Guid id, CancellationToken ct = default)
    {
        var history = await sender.Send(new GetSubscriptionTermHistoryQuery(id), ct);
        return Ok(ApiResponse<IReadOnlyList<SubscriptionTermHistoryDto>>.SuccessResponse(history));
    }

    [HttpGet("{id:guid}/usage")]
    [Authorize(Policy = Permissions.Subscriptions.ViewUsage)]
    public async Task<IActionResult> GetUsage([FromRoute] Guid id, CancellationToken ct = default)
    {
        var usage = await sender.Send(new GetSubscriptionUsageQuery(id), ct);
        return Ok(ApiResponse<TenantUsageDto>.SuccessResponse(usage));
    }

    [HttpGet("{id:guid}/activity")]
    [Authorize(Policy = Permissions.Subscriptions.ViewActivity)]
    public async Task<IActionResult> GetActivity(
        [FromRoute] Guid id,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 15,
        CancellationToken ct = default)
    {
        var activity = await sender.Send(new GetSubscriptionActivityQuery(id, pageNumber, pageSize), ct);
        return Ok(ApiResponse<PagedResult<SubscriptionActivityDto>>.SuccessResponse(activity));
    }

    [HttpGet("{id:guid}/plan-change-eligibility")]
    [Authorize(Policy = Permissions.Subscriptions.ChangePlan)]
    public async Task<IActionResult> GetPlanChangeEligibility(
        [FromRoute] Guid id,
        [FromQuery] int targetPlanId,
        [FromQuery] Guid? targetPlanPriceId = null,
        [FromQuery] BillingCycle? targetBillingCycle = null,
        CancellationToken ct = default)
    {
        var eligibility = await sender.Send(new GetPlanChangeEligibilityQuery(
            id, targetPlanId, targetPlanPriceId, targetBillingCycle), ct);
        return Ok(ApiResponse<PlanChangeEligibilityDto>.SuccessResponse(eligibility));
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Subscriptions.Create)]
    public async Task<IActionResult> Create(
        [FromBody] CreatePlatformSubscriptionRequest request,
        CancellationToken ct = default)
    {
        var subscriptionId = await sender.Send(new AssignTenantSubscriptionCommand(
            request.TenantId,
            request.PlanId,
            request.IsTrial,
            request.TrialDays,
            request.BillingCycle,
            request.PlanPriceId), ct);

        return StatusCode(
            (int)HttpStatusCode.Created,
            ApiResponse<object>.SuccessResponse(new { id = subscriptionId }, "Subscription created successfully.", HttpStatusCode.Created));
    }

    [HttpPost("{id:guid}/renew")]
    [Authorize(Policy = Permissions.Subscriptions.Renew)]
    public async Task<IActionResult> Renew(
        [FromRoute] Guid id,
        [FromBody] RenewTenantSubscriptionRequest? request,
        CancellationToken ct = default)
    {
        var sub = await sender.Send(new GetSubscriptionByIdQuery(id), ct);
        await sender.Send(new RenewTenantSubscriptionCommand(
            sub.TenantId,
            request?.BillingCycle,
            request?.CustomDays,
            request?.ExternalPaymentId,
            request?.RenewalMode ?? RenewalMode.KeepExistingTerms,
            request?.PlanPriceId,
            request?.ExpectedConcurrencyStamp), ct);

        return Ok(ApiResponse<object>.SuccessResponse(null, "Subscription renewed successfully."));
    }

    [HttpPut("{id:guid}/plan")]
    [Authorize(Policy = Permissions.Subscriptions.ChangePlan)]
    public async Task<IActionResult> ChangePlan(
        [FromRoute] Guid id,
        [FromBody] ChangeTenantPlanRequest request,
        CancellationToken ct = default)
    {
        var sub = await sender.Send(new GetSubscriptionByIdQuery(id), ct);
        await sender.Send(new ChangeTenantPlanCommand(
            sub.TenantId,
            request.NewPlanId,
            request.BillingCycle,
            request.CustomDays,
            request.PlanPriceId), ct);

        return Ok(ApiResponse<object>.SuccessResponse(null, "Subscription plan updated successfully."));
    }

    [HttpPost("{id:guid}/extend-trial")]
    [Authorize(Policy = Permissions.Subscriptions.ExtendTrial)]
    public async Task<IActionResult> ExtendTrial(
        [FromRoute] Guid id,
        [FromBody] ExtendTrialRequest request,
        CancellationToken ct = default)
    {
        await sender.Send(new ExtendTrialCommand(id, request.AdditionalDays, request.Reason), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Trial extended successfully."));
    }

    [HttpPost("{id:guid}/convert-trial")]
    [Authorize(Policy = Permissions.Subscriptions.ConvertTrial)]
    public async Task<IActionResult> ConvertTrial(
        [FromRoute] Guid id,
        [FromBody] ConvertTrialRequest? request,
        CancellationToken ct = default)
    {
        await sender.Send(new ConvertTrialCommand(
            id,
            request?.PlanId,
            request?.PlanPriceId,
            request?.BillingCycle,
            request?.AutoRenew ?? true), ct);

        return Ok(ApiResponse<object>.SuccessResponse(null, "Trial converted to active subscription successfully."));
    }

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Policy = Permissions.Subscriptions.Cancel)]
    public async Task<IActionResult> ScheduleCancellation(
        [FromRoute] Guid id,
        [FromBody] CancelTenantSubscriptionRequest request,
        CancellationToken ct = default)
    {
        var sub = await sender.Send(new GetSubscriptionByIdQuery(id), ct);
        await sender.Send(new CancelTenantSubscriptionCommand(sub.TenantId, request.Reason), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Subscription cancellation scheduled for period end."));
    }

    [HttpPost("{id:guid}/undo-cancellation")]
    [Authorize(Policy = Permissions.Subscriptions.UndoCancellation)]
    public async Task<IActionResult> UndoCancellation(
        [FromRoute] Guid id,
        [FromBody] UndoCancellationRequest? request,
        CancellationToken ct = default)
    {
        await sender.Send(new UndoScheduledCancellationCommand(id, request?.RestoreAutoRenew), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Scheduled cancellation reversed successfully."));
    }
}
