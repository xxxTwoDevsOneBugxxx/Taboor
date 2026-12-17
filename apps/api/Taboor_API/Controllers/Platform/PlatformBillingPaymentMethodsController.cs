using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.PaymentMethods.Commands.RegisterTokenizedPaymentMethod;
using Taboor_Application.Features.Billing.PaymentMethods.Commands.RemovePaymentMethod;
using Taboor_Application.Features.Billing.PaymentMethods.Commands.SetBackupPaymentMethod;
using Taboor_Application.Features.Billing.PaymentMethods.Commands.SetDefaultPaymentMethod;
using Taboor_Application.Features.Billing.PaymentMethods.DTOs;
using Taboor_Application.Features.Billing.PaymentMethods.Queries.GetTenantPaymentMethods;
using Taboor_Domain.Entities.Billing;

namespace Taboor_API.Controllers.Platform;

[Route("api/platform/billing/tenants/{tenantId:guid}/payment-methods")]
[ApiController]
[Authorize(Policy = Permissions.Billing.View)]
public sealed class PlatformBillingPaymentMethodsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromRoute] Guid tenantId,
        [FromQuery] BillingEnvironment? environment = null,
        [FromQuery] bool includeInactive = false,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetTenantPaymentMethodsQuery(tenantId, environment, includeInactive), ct);
        return Ok(ApiResponse<IReadOnlyList<TenantPaymentMethodDto>>.SuccessResponse(result));
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Billing.Collect)]
    public async Task<IActionResult> Register(
        [FromRoute] Guid tenantId,
        [FromBody] RegisterPaymentMethodRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new RegisterTokenizedPaymentMethodCommand(
                tenantId,
                request.ProviderKey,
                request.ProviderTokenReference,
                request.CardBrand,
                request.Last4,
                request.ExpMonth,
                request.ExpYear,
                request.SetAsDefault,
                request.SetAsBackup,
                request.BackupAuthorized),
            ct);
        return Ok(ApiResponse<TenantPaymentMethodDto>.SuccessResponse(result, "Payment method saved successfully."));
    }

    [HttpPatch("{id:guid}/default")]
    [Authorize(Policy = Permissions.Billing.Collect)]
    public async Task<IActionResult> SetDefault([FromRoute] Guid tenantId, [FromRoute] Guid id, CancellationToken ct = default)
    {
        var result = await sender.Send(new SetDefaultPaymentMethodCommand(tenantId, id), ct);
        return Ok(ApiResponse<TenantPaymentMethodDto>.SuccessResponse(result, "Default payment method updated."));
    }

    [HttpPatch("{id:guid}/backup")]
    [Authorize(Policy = Permissions.Billing.Collect)]
    public async Task<IActionResult> SetBackup(
        [FromRoute] Guid tenantId,
        [FromRoute] Guid id,
        [FromBody] SetBackupPaymentMethodRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new SetBackupPaymentMethodCommand(tenantId, id, request.IsBackup, request.BackupAuthorized), ct);
        return Ok(ApiResponse<TenantPaymentMethodDto>.SuccessResponse(result, "Backup payment method updated."));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Permissions.Billing.Collect)]
    public async Task<IActionResult> Remove([FromRoute] Guid tenantId, [FromRoute] Guid id, CancellationToken ct = default)
    {
        await sender.Send(new RemovePaymentMethodCommand(tenantId, id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Payment method removed."));
    }

    public sealed record RegisterPaymentMethodRequest(
        string ProviderKey,
        string ProviderTokenReference,
        string CardBrand,
        string Last4,
        int ExpMonth,
        int ExpYear,
        bool SetAsDefault = false,
        bool SetAsBackup = false,
        bool BackupAuthorized = false);

    public sealed record SetBackupPaymentMethodRequest(bool IsBackup, bool BackupAuthorized);
}
