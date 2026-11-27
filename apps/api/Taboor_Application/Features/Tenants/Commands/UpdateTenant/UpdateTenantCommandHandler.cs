using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;

namespace Taboor_Application.Features.Tenants.Commands.UpdateTenant;

/// <summary>
/// Handler for UpdateTenantCommand.
/// Applies profile updates via Tenant.UpdateProfile while keeping Slug immutable.
/// </summary>
public class UpdateTenantCommandHandler(IApplicationDbContext context)
    : IRequestHandler<UpdateTenantCommand>
{
    public async Task Handle(UpdateTenantCommand request, CancellationToken ct)
    {
        var tenant = await context.Tenants
            .FirstOrDefaultAsync(t => t.Id == request.Id, ct);

        if (tenant is null)
        {
            throw AppException.NotFound($"Tenant with ID ({request.Id}) was not found.");
        }

        tenant.UpdateProfile(
            request.Name,
            request.ContactEmail,
            request.ContactPhone,
            request.LogoUrl);

        await context.SaveChangesAsync(ct);
    }
}
