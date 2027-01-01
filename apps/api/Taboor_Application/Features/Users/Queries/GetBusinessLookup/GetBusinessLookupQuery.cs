using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Users.DTOs;

namespace Taboor_Application.Features.Users.Queries.GetBusinessLookup;

public record GetBusinessLookupQuery(string? Search = null) : IRequest<IReadOnlyList<TenantLookupDto>>;

public class GetBusinessLookupQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetBusinessLookupQuery, IReadOnlyList<TenantLookupDto>>
{
    public async Task<IReadOnlyList<TenantLookupDto>> Handle(GetBusinessLookupQuery request, CancellationToken ct)
    {
        var query = context.Tenants.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(t =>
                t.Name.ToLower().Contains(term)
                || t.Slug.ToLower().Contains(term));
        }

        return await query
            .OrderBy(t => t.Name)
            .Take(50)
            .Select(t => new TenantLookupDto(t.Id, t.Name, t.Slug, t.Status))
            .ToListAsync(ct);
    }
}
