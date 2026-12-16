using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Subscriptions.Commands.SendPriceChangeNotice;

public sealed record PriceChangeNoticeDto(
    Guid Id,
    Guid TenantId,
    Guid TenantSubscriptionId,
    Guid? NewPlanPriceId,
    decimal CurrentAgreedPrice,
    decimal NewAgreedPrice,
    string Currency,
    DateTime NotifiedAtUtc,
    DateTime EarliestEffectiveAtUtc);

public sealed record SendPriceChangeNoticeCommand(
    Guid SubscriptionId,
    Guid? NewPlanPriceId,
    decimal NewAgreedPrice,
    string? Notes = null) : IRequest<PriceChangeNoticeDto>;

public sealed class SendPriceChangeNoticeCommandHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService,
    ICurrentUserService currentUserService)
    : IRequestHandler<SendPriceChangeNoticeCommand, PriceChangeNoticeDto>
{
    public async Task<PriceChangeNoticeDto> Handle(SendPriceChangeNoticeCommand request, CancellationToken ct)
    {
        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        var sub = await context.TenantSubscriptions
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == request.SubscriptionId, ct)
            ?? throw AppException.NotFound("Subscription was not found.");

        var notice = PriceChangeNotice.Create(
            sub.TenantId,
            sub.Id,
            request.NewPlanPriceId,
            sub.AgreedPrice,
            request.NewAgreedPrice,
            sub.Currency,
            settings.PriceChangeNoticeMinimumDays,
            DateTime.UtcNow,
            currentUserService.UserId,
            request.Notes);

        context.PriceChangeNotices.Add(notice);
        await context.SaveChangesAsync(ct);

        return new PriceChangeNoticeDto(
            notice.Id,
            notice.TenantId,
            notice.TenantSubscriptionId,
            notice.NewPlanPriceId,
            notice.CurrentAgreedPrice,
            notice.NewAgreedPrice,
            notice.Currency,
            notice.NotifiedAtUtc,
            notice.EarliestEffectiveAtUtc);
    }
}
