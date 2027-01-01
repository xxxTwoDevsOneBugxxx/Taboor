using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Queries.GetTenantById;

/// <summary>
/// Query handler retrieving privacy-safe, permission-aware tenant profile, commercial subscriptions,
/// authorized members, and aggregate resource usage (never internal operational branch/service catalogs).
/// </summary>
public class GetTenantByIdQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService)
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
                t.Category,
                t.Description,
                t.HeadquartersAddress,
                t.WebsiteUrl,
                t.CountryCode,
                t.DefaultLanguage,
                t.TimeZone,
                t.Currency,
                t.CreationSource,
                t.ContactEmail,
                t.ContactPhone,
                t.Status,
                t.CreatedAt,
                t.UpdatedAt,
                t.SuspendedAt,
                t.SuspensionReason,
                t.IsDeleted,
                t.DeletedAt,
                t.DeletionReason,
                t.ConcurrencyStamp
            })
            .FirstOrDefaultAsync(ct);

        if (tenant is null)
        {
            throw AppException.NotFound($"Tenant with ID ({request.Id}) was not found.");
        }

        var userId = currentUserService.UserId ?? string.Empty;
        var canViewSensitive = await permissionService.HasPermissionAsync(userId, Permissions.Tenants.ViewSensitiveData, ct);
        var canViewMembers = await permissionService.HasPermissionAsync(userId, Permissions.Tenants.ViewMembers, ct);
        var canViewUsage = await permissionService.HasPermissionAsync(userId, Permissions.Tenants.ViewUsage, ct);

        var subscriptionEntities = await context.TenantSubscriptions
            .AsNoTracking()
            .Include(s => s.Plan)
            .Where(s => s.TenantId == request.Id)
            .OrderByDescending(s => s.StartDate)
            .ThenByDescending(s => s.CreatedAt)
            .ToListAsync(ct);

        var subscriptions = subscriptionEntities.Select(s => new TenantSubscriptionDto(
            Id: s.Id,
            PlanId: s.PlanId,
            PlanName: s.Plan.Name,
            Price: s.AgreedPrice,
            BillingCycle: s.BillingCycle,
            Status: s.Status,
            StartDate: s.StartDate,
            EndDate: s.EndDate,
            TrialEndsAt: s.TrialEndsAt,
            AutoRenew: s.AutoRenew,
            ExternalSubscriptionId: s.ExternalSubscriptionId,
            CanceledAt: s.CanceledAt,
            CancellationReason: s.CancellationReason,
            MaxBranches: s.MaxBranches,
            MaxServices: s.MaxServices,
            MaxServicesPerBranch: s.MaxServicesPerBranch,
            Currency: s.Currency,
            PlanPriceId: s.PlanPriceId,
            MaxStaff: s.MaxStaff,
            MaxStaffPerBranch: s.MaxStaffPerBranch,
            MaxCounters: s.MaxCounters,
            MaxCountersPerBranch: s.MaxCountersPerBranch,
            MaxMonthlyTickets: s.MaxMonthlyTickets,
            MaxMonthlyAppointments: s.MaxMonthlyAppointments,
            CancelAtPeriodEnd: s.CancelAtPeriodEnd,
            ScheduledCancellationEffectiveAt: s.ScheduledCancellationEffectiveAt,
            ScheduledCancellationReason: s.ScheduledCancellationReason,
            WasTrial: s.WasTrial,
            ConcurrencyStamp: s.ConcurrencyStamp)).ToList();

        var now = DateTime.UtcNow;
        IReadOnlyList<TenantMemberDto> members = [];
        if (canViewMembers)
        {
            var pendingInviteUserIds = (await context.UserInvitations
                .AsNoTracking()
                .Where(inv => inv.TenantId == request.Id
                    && inv.Status == InvitationStatus.Pending
                    && inv.ExpiresAt > now)
                .Select(inv => inv.UserId)
                .Distinct()
                .ToListAsync(ct))
                .ToHashSet(StringComparer.Ordinal);

            var memberRows = await context.TenantMembers
                .AsNoTracking()
                .Where(m => m.TenantId == request.Id)
                .OrderBy(m => m.Role)
                .ThenBy(m => m.JoinedAt)
                .Select(m => new
                {
                    m.Id,
                    m.UserId,
                    m.User.FullName,
                    m.User.Email,
                    m.User.PhoneNumber,
                    m.Role,
                    m.JobTitle,
                    m.IsActive,
                    m.JoinedAt
                })
                .ToListAsync(ct);

            members = memberRows.Select(m => new TenantMemberDto(
                Id: m.Id,
                UserId: m.UserId,
                FullName: m.FullName,
                Email: canViewSensitive ? m.Email : null,
                PhoneNumber: canViewSensitive ? m.PhoneNumber : null,
                Role: m.Role,
                JobTitle: m.JobTitle,
                IsActive: m.IsActive,
                HasPendingInvitation: !m.IsActive && pendingInviteUserIds.Contains(m.UserId),
                JoinedAt: m.JoinedAt)).ToList();
        }

        var latestSubscriptionEntity = subscriptionEntities.FirstOrDefault();
        TenantUsageDto? usage = canViewUsage
            ? await TenantUsageCalculator.CalculateAsync(context, request.Id, latestSubscriptionEntity, ct)
            : null;

        return new TenantDetailDto(
            Id: tenant.Id,
            Name: tenant.Name,
            Slug: tenant.Slug,
            LogoUrl: tenant.LogoUrl,
            Category: tenant.Category,
            Description: tenant.Description,
            HeadquartersAddress: tenant.HeadquartersAddress,
            WebsiteUrl: tenant.WebsiteUrl,
            CountryCode: tenant.CountryCode,
            DefaultLanguage: tenant.DefaultLanguage,
            TimeZone: tenant.TimeZone,
            Currency: tenant.Currency,
            CreationSource: tenant.CreationSource,
            ContactEmail: canViewSensitive ? tenant.ContactEmail : null,
            ContactPhone: canViewSensitive ? tenant.ContactPhone : null,
            Status: tenant.Status,
            CreatedAt: tenant.CreatedAt,
            UpdatedAt: tenant.UpdatedAt,
            SuspendedAt: tenant.SuspendedAt,
            SuspensionReason: tenant.SuspensionReason,
            IsDeleted: tenant.IsDeleted,
            DeletedAt: tenant.DeletedAt,
            DeletionReason: tenant.DeletionReason,
            ConcurrencyStamp: tenant.ConcurrencyStamp,
            CurrentSubscription: subscriptions.FirstOrDefault(),
            Subscriptions: subscriptions,
            Members: members,
            Usage: usage);
    }
}
