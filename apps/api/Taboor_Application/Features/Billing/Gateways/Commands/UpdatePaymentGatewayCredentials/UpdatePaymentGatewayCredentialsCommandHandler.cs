using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.ServiceInterfaces;
using Taboor_Application.Features.Billing.Gateways.DTOs;
using Taboor_Application.Features.Billing.Gateways.Queries.GetPaymentGateways;
using Taboor_Application.Features.History.Registry;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Gateways.Commands.UpdatePaymentGatewayCredentials;

public sealed class UpdatePaymentGatewayCredentialsCommandHandler(
    IApplicationDbContext context,
    IBillingCredentialProtector credentialProtector,
    ICurrentUserService currentUserService,
    IAuditLogService auditLogService)
    : IRequestHandler<UpdatePaymentGatewayCredentialsCommand, PaymentGatewayDto>
{
    public async Task<PaymentGatewayDto> Handle(UpdatePaymentGatewayCredentialsCommand request, CancellationToken ct)
    {
        var gateway = await context.PaymentGateways
            .FirstOrDefaultAsync(g => g.Id == request.GatewayId, ct)
            ?? throw AppException.NotFound("Payment gateway was not found.");

        if (!string.Equals(gateway.ConcurrencyStamp, request.ConcurrencyStamp.Trim(), StringComparison.Ordinal))
        {
            throw AppException.Conflict("Payment gateway was modified by another administrator. Please reload and try again.");
        }

        var credential = await context.PaymentGatewayCredentials
            .FirstOrDefaultAsync(c => c.PaymentGatewayId == gateway.Id && c.Environment == gateway.Environment, ct);

        if (credential is null)
        {
            credential = PaymentGatewayCredential.Create(gateway.Id, gateway.Environment);
            context.PaymentGatewayCredentials.Add(credential);
        }

        string? encApiKey = null;
        string? apiKeyLastFour = null;
        if (!request.ClearApiKey && !string.IsNullOrWhiteSpace(request.ApiKey))
        {
            encApiKey = credentialProtector.Protect(request.ApiKey);
            apiKeyLastFour = credentialProtector.ExtractLastFour(request.ApiKey);
        }

        string? encSecretKey = null;
        string? secretKeyLastFour = null;
        if (!request.ClearSecretKey && !string.IsNullOrWhiteSpace(request.SecretKey))
        {
            encSecretKey = credentialProtector.Protect(request.SecretKey);
            secretKeyLastFour = credentialProtector.ExtractLastFour(request.SecretKey);
        }

        string? encHmacSecret = null;
        string? hmacSecretLastFour = null;
        if (!request.ClearHmacSecret && !string.IsNullOrWhiteSpace(request.HmacSecret))
        {
            encHmacSecret = credentialProtector.Protect(request.HmacSecret);
            hmacSecretLastFour = credentialProtector.ExtractLastFour(request.HmacSecret);
        }

        credential.ApplySecretUpdates(
            encApiKey,
            apiKeyLastFour,
            request.ClearApiKey,
            encSecretKey,
            secretKeyLastFour,
            request.ClearSecretKey,
            encHmacSecret,
            hmacSecretLastFour,
            request.ClearHmacSecret,
            currentUserService.UserId);

        // Bump gateway stamp so subsequent gateway edits reflect credential state change.
        gateway.UpdateConfiguration(
            gateway.DisplayNameEn,
            gateway.DisplayNameAr,
            gateway.MerchantId,
            gateway.IntegrationId,
            gateway.IframeId,
            gateway.PublicKey,
            gateway.SupportedPaymentMethodsCsv);

        var metadata = new Dictionary<string, object?>
        {
            ["Environment"] = gateway.Environment.ToString(),
            ["ApiKeyAction"] = request.ClearApiKey ? "cleared" : !string.IsNullOrWhiteSpace(request.ApiKey) ? "rotated" : "unchanged",
            ["SecretKeyAction"] = request.ClearSecretKey ? "cleared" : !string.IsNullOrWhiteSpace(request.SecretKey) ? "rotated" : "unchanged",
            ["HmacSecretAction"] = request.ClearHmacSecret ? "cleared" : !string.IsNullOrWhiteSpace(request.HmacSecret) ? "rotated" : "unchanged"
        };

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingGatewayCredentialsUpdated,
                EntityType: "PaymentGateway",
                EntityId: gateway.Id.ToString(),
                Metadata: metadata,
                EventKey: HistoryEventKeys.BillingGatewayCredentialsUpdated,
                ActionKey: HistoryActionKeys.Update,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: $"{gateway.Key} ({gateway.Environment})",
                Scope: HistoryScope.Platform),
            saveChanges: false,
            ct: ct);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw AppException.Conflict("Payment gateway credentials were modified by another administrator. Please reload and try again.");
        }

        return GetPaymentGatewaysQueryHandler.MapDto(gateway, credential);
    }
}
