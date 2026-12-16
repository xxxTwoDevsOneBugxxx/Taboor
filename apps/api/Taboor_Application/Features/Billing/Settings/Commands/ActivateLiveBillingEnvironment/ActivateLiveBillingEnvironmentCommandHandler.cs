using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Settings.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Settings.Commands.ActivateLiveBillingEnvironment;

/// <summary>
/// Controlled foundation for Live environment activation.
/// Intentionally blocks activation until Step 06 Paymob production integration and provider readiness verification exist.
/// </summary>
public sealed class ActivateLiveBillingEnvironmentCommandHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService)
    : IRequestHandler<ActivateLiveBillingEnvironmentCommand, BillingSettingsDto>
{
    public async Task<BillingSettingsDto> Handle(ActivateLiveBillingEnvironmentCommand request, CancellationToken ct)
    {
        var entity = await context.BillingSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.SingletonKey == BillingSettings.DefaultSingletonKey, ct);

        if (entity is null)
        {
            await billingSettingsService.GetAuthoritativeAsync(ct);
            entity = await context.BillingSettings
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.SingletonKey == BillingSettings.DefaultSingletonKey, ct)
                ?? throw AppException.NotFound("Billing settings could not be initialized.");
        }

        if (!string.Equals(entity.ConcurrencyStamp, request.ConcurrencyStamp.Trim(), StringComparison.Ordinal))
        {
            throw AppException.Conflict("Billing settings were modified by another administrator. Please reload and try again.");
        }

        var hasEnabledLiveGatewayWithCredentials = await (
            from g in context.PaymentGateways.AsNoTracking()
            join c in context.PaymentGatewayCredentials.AsNoTracking()
                on new { g.Id, g.Environment } equals new { Id = c.PaymentGatewayId, c.Environment }
            where g.Environment == BillingEnvironment.Live
                && g.IsEnabled
                && c.EncryptedApiKey != null
                && c.EncryptedSecretKey != null
                && c.EncryptedHmacSecret != null
            select g.Id
        ).AnyAsync(ct);

        if (!hasEnabledLiveGatewayWithCredentials)
        {
            throw AppException.Conflict(
                "Live billing environment cannot be activated because no enabled Live payment gateway has complete encrypted credentials configured.");
        }

        // Even when Live credentials are stored, operational provider verification is implemented in Step 06.
        // Never fabricate provider readiness or activate Live processing prematurely.
        throw AppException.Conflict(
            "Live billing environment activation is blocked until Paymob production integration and live provider readiness verification are implemented.");
    }
}
