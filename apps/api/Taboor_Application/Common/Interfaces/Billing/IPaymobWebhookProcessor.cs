namespace Taboor_Application.Common.Interfaces.Billing;

public sealed record PaymobWebhookProcessResult(
    bool Duplicate,
    string Status,
    Guid? PaymentId,
    string? Message);

public interface IPaymobWebhookProcessor
{
    Task<PaymobWebhookProcessResult> ProcessAsync(
        string rawPayload,
        string? hmacQueryOrHeader,
        CancellationToken ct = default);
}
