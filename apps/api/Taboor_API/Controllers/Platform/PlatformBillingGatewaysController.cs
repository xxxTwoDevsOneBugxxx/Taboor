using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Billing.Gateways.Commands.SetDefaultPaymentGateway;
using Taboor_Application.Features.Billing.Gateways.Commands.TestPaymentGatewayConnection;
using Taboor_Application.Features.Billing.Gateways.Commands.TogglePaymentGateway;
using Taboor_Application.Features.Billing.Gateways.Commands.UpdatePaymentGatewayConfiguration;
using Taboor_Application.Features.Billing.Gateways.Commands.UpdatePaymentGatewayCredentials;
using Taboor_Application.Features.Billing.Gateways.DTOs;
using Taboor_Application.Features.Billing.Gateways.Queries.GetPaymentGateways;
using Taboor_Domain.Entities.Billing;

namespace Taboor_API.Controllers.Platform;

[Route("api/platform/billing/gateways")]
[ApiController]
[Authorize(Policy = Permissions.Billing.View)]
public sealed class PlatformBillingGatewaysController(ISender sender) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] BillingEnvironment? environment = null, CancellationToken ct = default)
    {
        var result = await sender.Send(new GetPaymentGatewaysQuery(environment), ct);
        return Ok(ApiResponse<IReadOnlyList<PaymentGatewayDto>>.SuccessResponse(result));
    }

    [HttpPut("{id:guid}/configuration")]
    [Authorize(Policy = Permissions.Billing.ManageGateways)]
    public async Task<IActionResult> UpdateConfiguration(
        [FromRoute] Guid id,
        [FromBody] UpdateGatewayConfigurationRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new UpdatePaymentGatewayConfigurationCommand(
                id,
                request.DisplayNameEn,
                request.DisplayNameAr,
                request.MerchantId,
                request.IntegrationId,
                request.IframeId,
                request.PublicKey,
                request.SupportedPaymentMethods,
                request.ConcurrencyStamp),
            ct);
        return Ok(ApiResponse<PaymentGatewayDto>.SuccessResponse(result, "Payment gateway configuration updated successfully."));
    }

    [HttpPatch("{id:guid}/toggle")]
    [Authorize(Policy = Permissions.Billing.ManageGateways)]
    public async Task<IActionResult> Toggle(
        [FromRoute] Guid id,
        [FromBody] ToggleGatewayRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new TogglePaymentGatewayCommand(id, request.IsEnabled, request.ConcurrencyStamp), ct);
        return Ok(ApiResponse<PaymentGatewayDto>.SuccessResponse(result, "Payment gateway availability updated successfully."));
    }

    [HttpPatch("{id:guid}/default")]
    [Authorize(Policy = Permissions.Billing.ManageGateways)]
    public async Task<IActionResult> SetDefault(
        [FromRoute] Guid id,
        [FromBody] SetDefaultGatewayRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new SetDefaultPaymentGatewayCommand(id, request.ConcurrencyStamp), ct);
        return Ok(ApiResponse<PaymentGatewayDto>.SuccessResponse(result, "Default payment gateway updated successfully."));
    }

    [HttpPut("{id:guid}/credentials")]
    [Authorize(Policy = Permissions.Billing.ManageGateways)]
    public async Task<IActionResult> UpdateCredentials(
        [FromRoute] Guid id,
        [FromBody] UpdateGatewayCredentialsRequest request,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new UpdatePaymentGatewayCredentialsCommand(
                id,
                request.ApiKey,
                request.ClearApiKey,
                request.SecretKey,
                request.ClearSecretKey,
                request.HmacSecret,
                request.ClearHmacSecret,
                request.ConcurrencyStamp),
            ct);
        return Ok(ApiResponse<PaymentGatewayDto>.SuccessResponse(result, "Payment gateway credentials updated successfully."));
    }

    [HttpPost("{id:guid}/test")]
    [Authorize(Policy = Permissions.Billing.ManageGateways)]
    public async Task<IActionResult> TestConnection(
        [FromRoute] Guid id,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new TestPaymentGatewayConnectionCommand(id), ct);
        return Ok(ApiResponse<GatewayConnectionTestResultDto>.SuccessResponse(result, result.MessageSafe));
    }

    public sealed record UpdateGatewayConfigurationRequest(
        string DisplayNameEn,
        string DisplayNameAr,
        string? MerchantId,
        string? IntegrationId,
        string? IframeId,
        string? PublicKey,
        IReadOnlyList<string>? SupportedPaymentMethods,
        string ConcurrencyStamp);

    public sealed record ToggleGatewayRequest(bool IsEnabled, string ConcurrencyStamp);

    public sealed record SetDefaultGatewayRequest(string ConcurrencyStamp);

    public sealed record UpdateGatewayCredentialsRequest(
        string? ApiKey,
        bool ClearApiKey,
        string? SecretKey,
        bool ClearSecretKey,
        string? HmacSecret,
        bool ClearHmacSecret,
        string ConcurrencyStamp);
}
