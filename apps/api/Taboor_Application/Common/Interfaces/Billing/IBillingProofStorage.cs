namespace Taboor_Application.Common.Interfaces.Billing;

public sealed record StoredBillingProof(
    string RelativePath,
    string ContentType,
    long SizeBytes);

public interface IBillingProofStorage
{
    Task<StoredBillingProof> SaveAsync(
        Guid tenantId,
        Guid paymentId,
        string fileName,
        string contentType,
        Stream content,
        CancellationToken ct = default);

    Task<(Stream Stream, string ContentType, string DownloadFileName)?> OpenReadAsync(
        string relativePath,
        CancellationToken ct = default);
}
