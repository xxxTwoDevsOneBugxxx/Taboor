using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Common.Interfaces.Billing;

public sealed record AllocatedDocumentNumber(
    string DocumentNumber,
    int Year,
    long SequenceNumber);

/// <summary>
/// Durable, concurrency-safe financial document number allocator.
/// Allocates sequential numbers per (DocumentType, Environment, Year) inside the active transaction.
/// </summary>
public interface IBillingDocumentNumberAllocator
{
    Task<AllocatedDocumentNumber> AllocateNextAsync(
        BillingDocumentType documentType,
        BillingEnvironment environment,
        BillingSettingsSnapshot settings,
        DateTime? issuedAtUtc = null,
        CancellationToken ct = default);
}
