using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.PaymentMethods.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.PaymentMethods.Commands.RegisterTokenizedPaymentMethod;

public sealed record RegisterTokenizedPaymentMethodCommand(
    Guid TenantId,
    string ProviderKey,
    string ProviderTokenReference,
    string CardBrand,
    string Last4,
    int ExpMonth,
    int ExpYear,
    bool SetAsDefault = false,
    bool SetAsBackup = false,
    bool BackupAuthorized = false) : IRequest<TenantPaymentMethodDto>;

public sealed class RegisterTokenizedPaymentMethodValidator : AbstractValidator<RegisterTokenizedPaymentMethodCommand>
{
    public RegisterTokenizedPaymentMethodValidator()
    {
        RuleFor(x => x.TenantId).NotEmpty();
        RuleFor(x => x.ProviderKey).NotEmpty().MaximumLength(64);
        RuleFor(x => x.ProviderTokenReference).NotEmpty().MaximumLength(255);
        RuleFor(x => x.CardBrand).NotEmpty().MaximumLength(32);
        RuleFor(x => x.Last4).NotEmpty().Length(4).Matches("^[0-9]{4}$");
        RuleFor(x => x.ExpMonth).InclusiveBetween(1, 12);
        RuleFor(x => x.ExpYear).GreaterThanOrEqualTo(DateTime.UtcNow.Year);
        RuleFor(x => x).Must(x => !(x.SetAsDefault && x.SetAsBackup))
            .WithMessage("A payment method cannot be both default and backup.");
        RuleFor(x => x).Must(x => !x.BackupAuthorized || x.SetAsBackup)
            .WithMessage("BackupAuthorized requires SetAsBackup = true.");
    }
}

public sealed class RegisterTokenizedPaymentMethodCommandHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService,
    IPaymentGatewayRegistry gatewayRegistry,
    IAuditLogService auditLogService)
    : IRequestHandler<RegisterTokenizedPaymentMethodCommand, TenantPaymentMethodDto>
{
    public async Task<TenantPaymentMethodDto> Handle(
        RegisterTokenizedPaymentMethodCommand request,
        CancellationToken ct)
    {
        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        var env = settings.ActiveEnvironment;
        var providerKey = request.ProviderKey.Trim().ToLowerInvariant();

        var gateway = await context.PaymentGateways
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.Key == providerKey && g.Environment == env, ct);

        if (gateway is null || !gateway.IsEnabled || !gateway.SupportsTokenization)
            throw AppException.Conflict($"Gateway '{providerKey}' does not support card tokenization in '{env}' mode.");

        var provider = gatewayRegistry.GetProvider(providerKey);
        if (provider is null || !provider.Capabilities.SupportsTokenization)
            throw AppException.Conflict($"Provider adapter '{providerKey}' does not support card tokenization.");

        var tenantExists = await context.Tenants.AsNoTracking().AnyAsync(t => t.Id == request.TenantId, ct);
        if (!tenantExists)
            throw AppException.NotFound("Tenant was not found.");

        var tokenRef = request.ProviderTokenReference.Trim();
        var existing = await context.TenantPaymentMethods
            .AsNoTracking()
            .FirstOrDefaultAsync(
                m => m.ProviderKey == providerKey && m.Environment == env && m.ProviderTokenReference == tokenRef,
                ct);

        var now = DateTime.UtcNow;
        if (existing is not null)
        {
            return Map(existing, now);
        }

        if (request.SetAsDefault)
        {
            var currentDefaults = await context.TenantPaymentMethods
                .Where(m => m.TenantId == request.TenantId && m.Environment == env && m.IsActive && m.IsDefault)
                .ToListAsync(ct);
            foreach (var d in currentDefaults) d.SetDefault(false);
            if (currentDefaults.Count > 0)
                await context.SaveChangesAsync(ct);
        }

        var method = TenantPaymentMethod.Create(
            request.TenantId,
            env,
            providerKey,
            tokenRef,
            request.CardBrand,
            request.Last4,
            request.ExpMonth,
            request.ExpYear,
            request.SetAsDefault,
            request.SetAsBackup,
            request.BackupAuthorized);

        context.TenantPaymentMethods.Add(method);

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                Action: HistoryEventKeys.BillingPaymentMethodRegistered,
                EntityType: "TenantPaymentMethod",
                EntityId: method.Id.ToString(),
                NewValues: new Dictionary<string, object?>
                {
                    ["ProviderKey"] = method.ProviderKey,
                    ["Environment"] = method.Environment.ToString(),
                    ["CardBrand"] = method.CardBrand,
                    ["Last4"] = method.Last4,
                    ["IsDefault"] = method.IsDefault,
                    ["IsBackup"] = method.IsBackup
                },
                EventKey: HistoryEventKeys.BillingPaymentMethodRegistered,
                ActionKey: HistoryActionKeys.Create,
                ModuleKey: HistoryModuleKeys.Billing,
                ResourceNameSnapshot: $"{method.CardBrand} •••• {method.Last4}",
                Scope: HistoryScope.Platform,
                TenantId: method.TenantId),
            saveChanges: false,
            ct: ct);

        await context.SaveChangesAsync(ct);
        return Map(method, now);
    }

    private static TenantPaymentMethodDto Map(TenantPaymentMethod m, DateTime now) => new(
        m.Id, m.TenantId, m.Environment, m.ProviderKey, m.CardBrand, m.Last4,
        m.ExpMonth, m.ExpYear, m.IsExpired(now), m.IsDefault, m.IsBackup,
        m.BackupAuthorized, m.IsActive, m.CreatedAtUtc, m.ConcurrencyStamp);
}
