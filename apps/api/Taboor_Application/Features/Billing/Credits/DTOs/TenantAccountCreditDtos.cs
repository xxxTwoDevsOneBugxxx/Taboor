using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Credits.DTOs;

public sealed record TenantAccountCreditLedgerEntryDto(
    Guid Id,
    decimal AmountDelta,
    decimal BalanceAfter,
    AccountCreditSourceType SourceType,
    string Reason,
    string? ActorUserId,
    string? ReferenceType,
    Guid? ReferenceId,
    DateTime CreatedAtUtc);

public sealed record TenantAccountCreditSummaryDto(
    Guid BalanceId,
    Guid TenantId,
    BillingEnvironment Environment,
    string Currency,
    decimal Balance,
    DateTime UpdatedAtUtc,
    IReadOnlyList<TenantAccountCreditLedgerEntryDto> Entries);
