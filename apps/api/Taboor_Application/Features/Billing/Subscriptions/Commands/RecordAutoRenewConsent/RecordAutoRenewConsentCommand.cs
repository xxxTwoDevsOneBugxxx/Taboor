using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Subscriptions.Commands.RecordAutoRenewConsent;

public sealed record AutoRenewConsentDto(
    Guid Id,
    Guid TenantId,
    Guid TenantSubscriptionId,
    bool IsConsented,
    DateTime ConsentedAtUtc,
    string ConsentSource,
    DateTime? RevokedAtUtc);

public sealed record RecordAutoRenewConsentCommand(
    Guid SubscriptionId,
    bool GrantConsent,
    string ConsentSource) : IRequest<AutoRenewConsentDto>;

public sealed class RecordAutoRenewConsentCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService)
    : IRequestHandler<RecordAutoRenewConsentCommand, AutoRenewConsentDto>
{
    public async Task<AutoRenewConsentDto> Handle(RecordAutoRenewConsentCommand request, CancellationToken ct)
    {
        var sub = await context.TenantSubscriptions
            .FirstOrDefaultAsync(s => s.Id == request.SubscriptionId, ct)
            ?? throw AppException.NotFound("Subscription was not found.");

        var activeConsents = await context.SubscriptionBillingConsents
            .Where(c => c.TenantSubscriptionId == sub.Id && c.IsConsented)
            .ToListAsync(ct);

        if (request.GrantConsent)
        {
            if (activeConsents.Count > 0)
            {
                var existing = activeConsents[0];
                return new AutoRenewConsentDto(
                    existing.Id, existing.TenantId, existing.TenantSubscriptionId,
                    existing.IsConsented, existing.ConsentedAtUtc, existing.ConsentSource, existing.RevokedAtUtc);
            }

            var consent = SubscriptionBillingConsent.Grant(
                sub.TenantId,
                sub.Id,
                string.IsNullOrWhiteSpace(request.ConsentSource) ? "PlatformAdmin" : request.ConsentSource,
                currentUserService.UserId);
            sub.SetAutoRenew(true);
            context.SubscriptionBillingConsents.Add(consent);
            await context.SaveChangesAsync(ct);

            return new AutoRenewConsentDto(
                consent.Id, consent.TenantId, consent.TenantSubscriptionId,
                consent.IsConsented, consent.ConsentedAtUtc, consent.ConsentSource, consent.RevokedAtUtc);
        }
        else
        {
            foreach (var c in activeConsents)
                c.Revoke(currentUserService.UserId);
            sub.SetAutoRenew(false);
            await context.SaveChangesAsync(ct);

            var latest = activeConsents.FirstOrDefault();
            return new AutoRenewConsentDto(
                latest?.Id ?? Guid.Empty,
                sub.TenantId,
                sub.Id,
                false,
                latest?.ConsentedAtUtc ?? DateTime.UtcNow,
                latest?.ConsentSource ?? request.ConsentSource,
                latest?.RevokedAtUtc ?? DateTime.UtcNow);
        }
    }
}
