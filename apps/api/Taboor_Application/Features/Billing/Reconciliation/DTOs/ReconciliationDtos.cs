using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Reconciliation.DTOs;

public sealed record ReconciliationDiscrepancyDto(
    Guid Id,
    Guid? TenantId,
    Guid? PaymentId,
    BillingEnvironment Environment,
    string ProviderKey,
    string? ExternalTransactionId,
    ReconciliationDiscrepancyType DiscrepancyType,
    ReconciliationDiscrepancyStatus Status,
    decimal? ExpectedAmount,
    decimal? ObservedAmount,
    string? Currency,
    string Summary,
    string? ResolutionNotes,
    DateTime CreatedAtUtc,
    DateTime? ResolvedAtUtc);

public sealed record ReconciliationRunDto(
    Guid Id,
    BillingEnvironment Environment,
    string ProviderKey,
    DateTime PeriodStartUtc,
    DateTime PeriodEndUtc,
    int TotalChecked,
    int DiscrepanciesFound,
    DateTime StartedAtUtc,
    DateTime? CompletedAtUtc,
    IReadOnlyList<ReconciliationDiscrepancyDto> Discrepancies,
    bool HasMore = false,
    Guid? NextCursorPaymentId = null,
    bool ProviderListingSupported = false);
