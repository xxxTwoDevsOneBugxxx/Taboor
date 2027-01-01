using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.Credits.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Credits.Queries.GetTenantAccountCredits;

public sealed record GetTenantAccountCreditsQuery(
    Guid TenantId,
    BillingEnvironment? Environment = null,
    string? Currency = null) : IRequest<TenantAccountCreditSummaryDto>;

public sealed class GetTenantAccountCreditsQueryHandler(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService)
    : IRequestHandler<GetTenantAccountCreditsQuery, TenantAccountCreditSummaryDto>
{
    public async Task<TenantAccountCreditSummaryDto> Handle(GetTenantAccountCreditsQuery request, CancellationToken ct)
    {
        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        var env = request.Environment ?? settings.ActiveEnvironment;
        var currency = BillingMoney.NormalizeCurrency(request.Currency ?? settings.DefaultCurrency);

        var balance = await context.TenantAccountCreditBalances
            .AsNoTracking()
            .Where(b => b.TenantId == request.TenantId && b.Environment == env && b.Currency == currency)
            .Select(b => new
            {
                b.Id,
                b.TenantId,
                b.Environment,
                b.Currency,
                b.Balance,
                b.UpdatedAtUtc,
                Entries = b.Entries
                    .OrderByDescending(e => e.CreatedAtUtc)
                    .Select(e => new TenantAccountCreditLedgerEntryDto(
                        e.Id, e.AmountDelta, e.BalanceAfter, e.SourceType, e.Reason,
                        e.ActorUserId, e.ReferenceType, e.ReferenceId, e.CreatedAtUtc))
                    .ToList()
            })
            .FirstOrDefaultAsync(ct);

        if (balance is null)
        {
            return new TenantAccountCreditSummaryDto(
                Guid.Empty, request.TenantId, env, currency, 0m, DateTime.UtcNow, []);
        }

        return new TenantAccountCreditSummaryDto(
            balance.Id, balance.TenantId, balance.Environment, balance.Currency,
            balance.Balance, balance.UpdatedAtUtc, balance.Entries);
    }
}
