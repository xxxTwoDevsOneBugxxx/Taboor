using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Invoices.DTOs;
using Taboor_Application.Features.Billing.ManualBilling.Commands.ActivateSubscriptionOverride;
using Taboor_Application.Features.Billing.ManualBilling.DTOs;
using Taboor_Application.Features.Billing.Subscriptions.Commands.CancelScheduledPlanChange;
using Taboor_Application.Features.Billing.Subscriptions.Commands.ExpireGracePeriod;
using Taboor_Application.Features.Billing.Subscriptions.Commands.InitiatePaidUpgrade;
using Taboor_Application.Features.Billing.Subscriptions.Commands.ProcessSubscriptionRenewalBilling;
using Taboor_Application.Features.Billing.Subscriptions.Commands.RecordAutoRenewConsent;
using Taboor_Application.Features.Billing.Subscriptions.Commands.SchedulePlanDowngrade;
using Taboor_Application.Features.Billing.Subscriptions.Commands.SendPriceChangeNotice;

namespace Taboor_API.Controllers.Platform;

[Route("api/platform/billing/subscriptions")]
[ApiController]
[Authorize(Policy = Permissions.Billing.View)]
public sealed class PlatformBillingSubscriptionsController(ISender sender) : ControllerBase
{
    [HttpPost("{id:guid}/activate-override")]
    [Authorize(Policy = Permissions.Billing.Override)]
    public async Task<IActionResult> ActivateOverride(
        [FromRoute] Guid id,
        [FromBody] ActivateSubscriptionOverrideRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new ActivateSubscriptionOverrideCommand(id, request.Reason), ct);
        return Ok(ApiResponse<ActivationOverrideResultDto>.SuccessResponse(
            result, "Subscription activated via administrative override."));
    }

    [HttpPost("{id:guid}/renewal-invoice")]
    [Authorize(Policy = Permissions.Billing.Collect)]
    public async Task<IActionResult> IssueRenewalInvoice(
        [FromRoute] Guid id,
        [FromQuery] bool enterGraceIfDue = true,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new ProcessSubscriptionRenewalBillingCommand(id, enterGraceIfDue), ct);
        return Ok(ApiResponse<BillingInvoiceDetailDto>.SuccessResponse(result, "Renewal invoice issued."));
    }

    [HttpPost("{id:guid}/expire-grace")]
    [Authorize(Policy = Permissions.Billing.ManageInvoices)]
    public async Task<IActionResult> ExpireGrace([FromRoute] Guid id, CancellationToken ct = default)
    {
        var status = await sender.Send(new ExpireGracePeriodCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(new { status }, "Grace period expiration processed."));
    }

    [HttpPost("{id:guid}/auto-renew-consent")]
    [Authorize(Policy = Permissions.Billing.Collect)]
    public async Task<IActionResult> RecordAutoRenewConsent(
        [FromRoute] Guid id,
        [FromBody] AutoRenewConsentRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new RecordAutoRenewConsentCommand(id, request.GrantConsent, request.ConsentSource), ct);
        return Ok(ApiResponse<AutoRenewConsentDto>.SuccessResponse(result, "Auto-renew consent updated."));
    }

    [HttpPost("{id:guid}/schedule-downgrade")]
    [Authorize(Policy = Permissions.Billing.Collect)]
    public async Task<IActionResult> ScheduleDowngrade(
        [FromRoute] Guid id,
        [FromBody] ScheduleDowngradeRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new SchedulePlanDowngradeCommand(id, request.TargetPlanId, request.TargetPlanPriceId, request.Reason),
            ct);
        return Ok(ApiResponse<ScheduledPlanChangeDto>.SuccessResponse(result, "Downgrade scheduled for period end."));
    }

    [HttpPost("{id:guid}/cancel-scheduled-downgrade")]
    [Authorize(Policy = Permissions.Billing.Collect)]
    public async Task<IActionResult> CancelScheduledDowngrade([FromRoute] Guid id, CancellationToken ct = default)
    {
        await sender.Send(new CancelScheduledPlanChangeCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Scheduled plan change canceled."));
    }

    [HttpPost("{id:guid}/price-change-notice")]
    [Authorize(Policy = Permissions.Billing.ManageInvoices)]
    public async Task<IActionResult> SendPriceChangeNotice(
        [FromRoute] Guid id,
        [FromBody] SendPriceChangeNoticeRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new SendPriceChangeNoticeCommand(id, request.NewPlanPriceId, request.NewAgreedPrice, request.Notes),
            ct);
        return Ok(ApiResponse<PriceChangeNoticeDto>.SuccessResponse(result, "Price change notice recorded."));
    }

    [HttpPost("{id:guid}/upgrade")]
    [Authorize(Policy = Permissions.Billing.Collect)]
    public async Task<IActionResult> InitiateUpgrade(
        [FromRoute] Guid id,
        [FromBody] InitiateUpgradeRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new InitiatePaidUpgradeCommand(id, request.TargetPlanId, request.TargetPlanPriceId, request.CompensatingOfferAmount, request.OfferCode),
            ct);
        return Ok(ApiResponse<BillingInvoiceDetailDto>.SuccessResponse(result, "Upgrade invoice issued."));
    }

    public sealed record ActivateSubscriptionOverrideRequest(string Reason);
    public sealed record AutoRenewConsentRequest(bool GrantConsent, string ConsentSource = "PlatformAdmin");
    public sealed record ScheduleDowngradeRequest(int TargetPlanId, Guid TargetPlanPriceId, string? Reason = null);
    public sealed record SendPriceChangeNoticeRequest(Guid? NewPlanPriceId, decimal NewAgreedPrice, string? Notes = null);
    public sealed record InitiateUpgradeRequest(int TargetPlanId, Guid TargetPlanPriceId, decimal CompensatingOfferAmount = 0m, string? OfferCode = null);
}
