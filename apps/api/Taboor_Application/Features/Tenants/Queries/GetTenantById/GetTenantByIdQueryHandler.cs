using System.Globalization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Branches.DTOs;
using Taboor_Application.Features.Services.DTOs;
using Taboor_Application.Features.Tenants.DTOs;

namespace Taboor_Application.Features.Tenants.Queries.GetTenantById;

/// <summary>
/// Query handler retrieving complete tenant profile, subscriptions, team roster, and branches.
/// </summary>
public class GetTenantByIdQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetTenantByIdQuery, TenantDetailDto>
{
    public async Task<TenantDetailDto> Handle(GetTenantByIdQuery request, CancellationToken ct)
    {
        var tenant = await context.Tenants
            .AsNoTracking()
            .Where(t => t.Id == request.Id)
            .Select(t => new
            {
                t.Id,
                t.Name,
                t.Slug,
                t.LogoUrl,
                t.ContactEmail,
                t.ContactPhone,
                t.Status,
                t.CreatedAt,
                t.UpdatedAt
            })
            .FirstOrDefaultAsync(ct);

        if (tenant is null)
        {
            throw AppException.NotFound($"Tenant with ID ({request.Id}) was not found.");
        }

        var subscriptions = await context.TenantSubscriptions
            .AsNoTracking()
            .Where(s => s.TenantId == request.Id)
            .OrderByDescending(s => s.StartDate)
            .Select(s => new TenantSubscriptionDto(
                s.Id,
                s.PlanId,
                s.Plan.Name,
                s.AgreedPrice,
                s.BillingCycle,
                s.Status,
                s.StartDate,
                s.EndDate,
                s.TrialEndsAt,
                s.AutoRenew,
                s.ExternalSubscriptionId,
                s.CanceledAt,
                s.CancellationReason,
                s.MaxBranches,
                s.MaxServices,
                s.MaxServicesPerBranch,
                s.Currency,
                s.PlanPriceId,
                s.MaxStaff))
            .ToListAsync(ct);

        var members = await context.TenantMembers
            .AsNoTracking()
            .Where(m => m.TenantId == request.Id)
            .OrderBy(m => m.Role)
            .ThenBy(m => m.JoinedAt)
            .Select(m => new TenantMemberDto(
                m.Id,
                m.UserId,
                m.User.FullName,
                m.User.Email!,
                m.User.PhoneNumber!,
                m.Role,
                m.JobTitle,
                m.IsActive,
                m.JoinedAt))
            .ToListAsync(ct);

        var branchRows = await context.Branches
            .AsNoTracking()
            .Where(b => b.TenantId == request.Id)
            .OrderByDescending(b => b.IsActive)
            .ThenBy(b => b.Name)
            .Select(b => new
            {
                b.Id,
                b.TenantId,
                b.Name,
                b.Address,
                b.City,
                b.Phone,
                b.Latitude,
                b.Longitude,
                b.GoogleMapsUrl,
                b.IsActive,
                b.CreatedAt,
                b.UpdatedAt,
                ActiveServicesCount = b.BranchServices.Count(bs => bs.IsActive && bs.Service.IsActive),
                WorkingHours = b.WorkingHours
                    .OrderBy(h => h.DayOfWeek)
                    .Select(h => new
                    {
                        h.DayOfWeek,
                        h.IsOpen,
                        h.OpenTime,
                        h.CloseTime
                    })
                    .ToList()
            })
            .ToListAsync(ct);

        var branches = branchRows
            .Select(b => new BranchDto(
                b.Id,
                b.TenantId,
                b.Name,
                b.Address,
                b.City,
                b.Phone,
                b.Latitude,
                b.Longitude,
                b.GoogleMapsUrl,
                b.IsActive,
                b.CreatedAt,
                b.UpdatedAt,
                b.WorkingHours
                    .Select(h => new BranchWorkingHourDto(
                        h.DayOfWeek,
                        h.IsOpen,
                        h.OpenTime.HasValue ? h.OpenTime.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : null,
                        h.CloseTime.HasValue ? h.CloseTime.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : null))
                    .ToList(),
                b.ActiveServicesCount))
            .ToList();

        var services = await context.Services
            .AsNoTracking()
            .Where(s => s.TenantId == request.Id)
            .OrderByDescending(s => s.IsActive)
            .ThenBy(s => s.TicketPrefix)
            .ThenBy(s => s.Name)
            .Select(s => new ServiceDto(
                s.Id,
                s.TenantId,
                s.Name,
                s.Description,
                s.TicketPrefix,
                s.EstimatedDurationMinutes,
                s.Price,
                s.IsActive,
                s.CreatedAt,
                s.UpdatedAt,
                s.BranchServices
                    .OrderBy(bs => bs.Branch.Name)
                    .Select(bs => new ServiceBranchAssignmentDto(
                        bs.BranchId,
                        bs.Branch.Name,
                        bs.Branch.IsActive,
                        bs.IsActive))
                    .ToList()))
            .ToListAsync(ct);

        var currentSub = subscriptions.FirstOrDefault();

        return new TenantDetailDto(
            tenant.Id,
            tenant.Name,
            tenant.Slug,
            tenant.LogoUrl,
            tenant.ContactEmail,
            tenant.ContactPhone,
            tenant.Status,
            tenant.CreatedAt,
            tenant.UpdatedAt,
            currentSub,
            subscriptions,
            members,
            branches,
            services);
    }
}
