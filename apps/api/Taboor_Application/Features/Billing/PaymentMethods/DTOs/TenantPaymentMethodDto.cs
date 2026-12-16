using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.PaymentMethods.DTOs;

public sealed record TenantPaymentMethodDto(
    Guid Id,
    Guid TenantId,
    BillingEnvironment Environment,
    string ProviderKey,
    string CardBrand,
    string Last4,
    int ExpMonth,
    int ExpYear,
    bool IsExpired,
    bool IsDefault,
    bool IsBackup,
    bool BackupAuthorized,
    bool IsActive,
    DateTime CreatedAtUtc,
    string ConcurrencyStamp);
