using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Infrastructure.Services.Billing.Paymob;

namespace Taboor_API.Controllers;

[Route("api/webhooks/paymob")]
[ApiController]
[AllowAnonymous]
public sealed class PaymobWebhookController(IPaymobWebhookProcessor webhookProcessor) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Receive(
        [FromQuery] string? hmac = null,
        CancellationToken ct = default)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        var rawBody = await reader.ReadToEndAsync(ct);

        var providedHmac = !string.IsNullOrWhiteSpace(hmac)
            ? hmac
            : Request.Headers["hmac"].FirstOrDefault();

        var result = await webhookProcessor.ProcessAsync(rawBody, providedHmac, ct);
        return Ok(ApiResponse<PaymobWebhookProcessResult>.SuccessResponse(result));
    }
}
