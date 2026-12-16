using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Billing.PaymentMethods.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.PaymentMethods.Queries.GetTenantPaymentMethods;

public sealed record GetTenantPaymentMethodsQuery(
    Guid TenantId,
    BillingEnvironment? Environment = null,
    bool IncludeInactive = false) : IRequest<IReadOnlyList<TenantPaymentMethodDto>>;

public sealed class GetTenantPaymentMethodsQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetTenantPaymentMethodsQuery, IReadOnlyList<TenantPaymentMethodDto>>
{
    public async Task<IReadOnlyList<TenantPaymentMethodDto>> Handle(
        GetTenantPaymentMethodsQuery request,
        CancellationToken ct)
    {
        var query = context.TenantPaymentMethods
            .AsNoTracking()
            .Where(m => m.TenantId == request.TenantId);

        if (request.Environment.HasValue)
            query = query.Where(m => m.Environment == request.Environment.Value);

        if (!request.IncludeInactive)
            query = query.Where(m => m.IsActive);

        var now = DateTime.UtcNow;
        var rows = await query
            .OrderByDescending(m => m.IsDefault)
            .ThenByDescending(m => m.IsBackup)
            .ThenByDescending(m => m.CreatedAtUtc)
            .ToListAsync(ct);

        return rows.Select(m => new TenantPaymentMethodDto(
            m.Id,
            m.TenantId,
            m.Environment,
            m.ProviderKey,
            m.CardBrand,
            m.Last4,
            m.ExpMonth,
            m.ExpYear,
            m.IsExpired(now),
            m.IsDefault,
            m.IsBackup,
            m.BackupAuthorized,
            m.IsActive,
            m.CreatedAtUtc,
            m.ConcurrencyStamp)).ToList();
    }
}
