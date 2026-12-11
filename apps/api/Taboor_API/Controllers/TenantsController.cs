using System.Net;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_API.Services;
using Taboor_Application.Common;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.History.DTOs;
using Taboor_Application.Features.Tenants.Commands.ActivateTenant;
using Taboor_Application.Features.Tenants.Commands.AssignTenantSubscription;
using Taboor_Application.Features.Tenants.Commands.CancelTenantSubscription;
using Taboor_Application.Features.Tenants.Commands.ChangeTenantPlan;
using Taboor_Application.Features.Tenants.Commands.CreateTenant;
using Taboor_Application.Features.Tenants.Commands.Members;
using Taboor_Application.Features.Tenants.Commands.Ownership;
using Taboor_Application.Features.Tenants.Commands.PermanentDeleteTenant;
using Taboor_Application.Features.Tenants.Commands.RenewTenantSubscription;
using Taboor_Application.Features.Tenants.Commands.RestoreTenant;
using Taboor_Application.Features.Tenants.Commands.SoftDeleteTenant;
using Taboor_Application.Features.Tenants.Commands.SuspendTenant;
using Taboor_Application.Features.Tenants.Commands.UpdateTenant;
using Taboor_Application.Features.Tenants.DTOs;
using Taboor_Application.Features.Tenants.Queries.GetAllTenants;
using Taboor_Application.Features.Tenants.Queries.GetTenantActivity;
using Taboor_Application.Features.Tenants.Queries.GetTenantById;
using Taboor_Application.Features.Tenants.Queries.GetTenantMembers;
using Taboor_Application.Features.Tenants.Queries.GetTenantPermanentDeleteEligibility;
using Taboor_Application.Features.Tenants.Queries.GetTenantSummary;
using Taboor_Application.Features.Tenants.Queries.GetTenantUsage;
using Taboor_Application.Features.Tenants.Requests;
using Taboor_Domain.Entities;

namespace Taboor_API.Controllers;

/// <summary>
/// Controller for Platform Admin to query and oversee all subscribed tenants and their accounts.
/// Thin driving adapter that delegates query processing directly to MediatR slices.
/// </summary>
[Route("api/[controller]")]
[ApiController]
[Authorize]
public class TenantsController(
    ISender sender,
    IWebHostEnvironment env,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = Permissions.Tenants.View)]
    public async Task<IActionResult> GetAll(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? search = null,
        [FromQuery] TenantStatus? status = null,
        [FromQuery] SubscriptionStatus? subStatus = null,
        [FromQuery] bool noSubscription = false,
        [FromQuery] int? planId = null,
        [FromQuery] BusinessCategory? category = null,
        [FromQuery] TenantCreationSource? creationSource = null,
        [FromQuery] bool deletedOnly = false,
        [FromQuery] string? sortBy = null,
        [FromQuery] bool sortDescending = true,
        [FromQuery] bool hasBranchesOnly = false,
        CancellationToken ct = default)
    {
        var query = new GetAllTenantsQuery(
            pageNumber,
            pageSize,
            search,
            status,
            subStatus,
            noSubscription,
            planId,
            category,
            creationSource,
            deletedOnly,
            sortBy,
            sortDescending,
            hasBranchesOnly);

        var result = await sender.Send(query, ct);

        return Ok(ApiResponse<IReadOnlyList<TenantListItemDto>>.PagedSuccess(
            result.Items,
            result.PageNumber,
            result.PageSize,
            result.TotalCount));
    }

    [HttpGet("summary")]
    [Authorize(Policy = Permissions.Tenants.View)]
    public async Task<IActionResult> GetSummary(CancellationToken ct = default)
    {
        var summary = await sender.Send(new GetTenantSummaryQuery(), ct);
        return Ok(ApiResponse<TenantSummaryDto>.SuccessResponse(summary));
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = Permissions.Tenants.View)]
    public async Task<IActionResult> GetById([FromRoute] Guid id, CancellationToken ct = default)
    {
        var tenant = await sender.Send(new GetTenantByIdQuery(id), ct);
        return Ok(ApiResponse<TenantDetailDto>.SuccessResponse(tenant));
    }

    [HttpGet("{id:guid}/usage")]
    [Authorize(Policy = Permissions.Tenants.ViewUsage)]
    public async Task<IActionResult> GetUsage([FromRoute] Guid id, CancellationToken ct = default)
    {
        var usage = await sender.Send(new GetTenantUsageQuery(id), ct);
        return Ok(ApiResponse<TenantUsageDto>.SuccessResponse(usage));
    }

    [HttpGet("{id:guid}/members")]
    [Authorize(Policy = Permissions.Tenants.ViewMembers)]
    public async Task<IActionResult> GetMembers([FromRoute] Guid id, CancellationToken ct = default)
    {
        var members = await sender.Send(new GetTenantMembersQuery(id), ct);
        return Ok(ApiResponse<IReadOnlyList<TenantMemberDto>>.SuccessResponse(members));
    }

    [HttpGet("{id:guid}/activity")]
    [Authorize(Policy = Permissions.Tenants.ViewActivity)]
    public async Task<IActionResult> GetActivity(
        [FromRoute] Guid id,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 15,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetTenantActivityQuery(id, pageNumber, pageSize), ct);
        return Ok(ApiResponse<IReadOnlyList<TenantActivityDto>>.PagedSuccess(
            result.Items, result.PageNumber, result.PageSize, result.TotalCount));
    }

    [HttpGet("{id:guid}/permanent-delete-eligibility")]
    [Authorize(Policy = Permissions.Tenants.PermanentDelete)]
    public async Task<IActionResult> GetPermanentDeleteEligibility(
        [FromRoute] Guid id,
        CancellationToken ct = default)
    {
        var eligibility = await sender.Send(new GetTenantPermanentDeleteEligibilityQuery(id), ct);
        return Ok(ApiResponse<TenantPermanentDeleteEligibilityDto>.SuccessResponse(eligibility));
    }

    [HttpPost("logo")]
    [RequestSizeLimit(TenantLogoStorage.MaxFileSizeBytes)]
    public async Task<IActionResult> UploadLogo(IFormFile file, CancellationToken ct = default)
    {
        var userId = currentUserService.UserId;
        var canUpload = !string.IsNullOrWhiteSpace(userId) &&
            (await permissionService.HasPermissionAsync(userId, Permissions.Tenants.Create, ct) ||
             await permissionService.HasPermissionAsync(userId, Permissions.Tenants.Edit, ct));

        if (!canUpload)
        {
            return Forbid();
        }

        var logoUrl = await TenantLogoStorage.SaveLogoAsync(file, env, ct);
        return Ok(ApiResponse<object>.SuccessResponse(new { logoUrl }, "Logo uploaded successfully."));
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Tenants.Create)]
    public async Task<IActionResult> Create(
        [FromBody] CreateTenantCommand command,
        CancellationToken ct = default)
    {
        var id = await sender.Send(command, ct);

        return CreatedAtAction(
            nameof(GetById),
            new { id },
            ApiResponse<object>.SuccessResponse(
                new { id },
                "Tenant created successfully.",
                HttpStatusCode.Created));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = Permissions.Tenants.Edit)]
    public async Task<IActionResult> Update(
        [FromRoute] Guid id,
        [FromBody] UpdateTenantRequest request,
        CancellationToken ct = default)
    {
        var command = new UpdateTenantCommand(
            id,
            request.Name,
            request.ContactEmail,
            request.ContactPhone,
            request.LogoUrl,
            request.Category,
            request.Description,
            request.HeadquartersAddress,
            request.WebsiteUrl,
            request.ConcurrencyStamp);

        await sender.Send(command, ct);

        return Ok(ApiResponse<object>.SuccessResponse(
            null,
            "Tenant updated successfully."));
    }

    [HttpPatch("{id:guid}/activate")]
    [Authorize(Policy = Permissions.Tenants.Activate)]
    public async Task<IActionResult> Activate([FromRoute] Guid id, CancellationToken ct = default)
    {
        await sender.Send(new ActivateTenantCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Tenant activated successfully."));
    }

    [HttpPatch("{id:guid}/suspend")]
    [Authorize(Policy = Permissions.Tenants.Suspend)]
    public async Task<IActionResult> Suspend(
        [FromRoute] Guid id,
        [FromBody] SuspendTenantRequest? request = null,
        CancellationToken ct = default)
    {
        await sender.Send(new SuspendTenantCommand(id, request?.Reason), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Tenant suspended successfully."));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Permissions.Tenants.Delete)]
    public async Task<IActionResult> SoftDelete(
        [FromRoute] Guid id,
        [FromBody] SoftDeleteTenantRequest? request = null,
        CancellationToken ct = default)
    {
        await sender.Send(new SoftDeleteTenantCommand(id, request?.Reason), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Tenant soft-deleted successfully."));
    }

    [HttpPost("{id:guid}/restore")]
    [Authorize(Policy = Permissions.Tenants.Restore)]
    public async Task<IActionResult> Restore([FromRoute] Guid id, CancellationToken ct = default)
    {
        await sender.Send(new RestoreTenantCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Tenant restored successfully."));
    }

    [HttpDelete("{id:guid}/permanent")]
    [Authorize(Policy = Permissions.Tenants.PermanentDelete)]
    public async Task<IActionResult> PermanentDelete(
        [FromRoute] Guid id,
        [FromBody] PermanentDeleteTenantRequest request,
        CancellationToken ct = default)
    {
        await sender.Send(new PermanentDeleteTenantCommand(id, request.ConfirmationText), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Tenant permanently deleted."));
    }

    [HttpPost("{id:guid}/members")]
    [Authorize(Policy = Permissions.Tenants.ManageMembers)]
    public async Task<IActionResult> AddOrInviteMember(
        [FromRoute] Guid id,
        [FromBody] AddOrInviteTenantMemberRequest request,
        CancellationToken ct = default)
    {
        var member = await sender.Send(new AddOrInviteTenantMemberCommand(
            id,
            request.Role,
            request.JobTitle,
            request.ExistingUserId,
            request.FullName,
            request.Email,
            request.PhoneNumber), ct);

        return Ok(ApiResponse<TenantMemberDto>.SuccessResponse(member, "Member added successfully."));
    }

    [HttpPut("{id:guid}/members/{memberId:guid}")]
    [Authorize(Policy = Permissions.Tenants.ManageMembers)]
    public async Task<IActionResult> UpdateMember(
        [FromRoute] Guid id,
        [FromRoute] Guid memberId,
        [FromBody] UpdateTenantMemberRequest request,
        CancellationToken ct = default)
    {
        var member = await sender.Send(
            new UpdateTenantMemberCommand(id, memberId, request.Role, request.JobTitle), ct);
        return Ok(ApiResponse<TenantMemberDto>.SuccessResponse(member, "Member updated successfully."));
    }

    [HttpPatch("{id:guid}/members/{memberId:guid}/activate")]
    [Authorize(Policy = Permissions.Tenants.ManageMembers)]
    public async Task<IActionResult> ActivateMember(
        [FromRoute] Guid id,
        [FromRoute] Guid memberId,
        CancellationToken ct = default)
    {
        await sender.Send(new SetTenantMemberStatusCommand(id, memberId, true), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Member activated successfully."));
    }

    [HttpPatch("{id:guid}/members/{memberId:guid}/deactivate")]
    [Authorize(Policy = Permissions.Tenants.ManageMembers)]
    public async Task<IActionResult> DeactivateMember(
        [FromRoute] Guid id,
        [FromRoute] Guid memberId,
        CancellationToken ct = default)
    {
        await sender.Send(new SetTenantMemberStatusCommand(id, memberId, false), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Member deactivated successfully."));
    }

    [HttpDelete("{id:guid}/members/{memberId:guid}")]
    [Authorize(Policy = Permissions.Tenants.ManageMembers)]
    public async Task<IActionResult> RemoveMember(
        [FromRoute] Guid id,
        [FromRoute] Guid memberId,
        CancellationToken ct = default)
    {
        await sender.Send(new RemoveTenantMemberCommand(id, memberId), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Member removed successfully."));
    }

    [HttpPost("{id:guid}/ownership/transfer")]
    [Authorize(Policy = Permissions.Tenants.ManageOwnership)]
    public async Task<IActionResult> TransferOwnership(
        [FromRoute] Guid id,
        [FromBody] TransferTenantOwnershipRequest request,
        CancellationToken ct = default)
    {
        await sender.Send(new TransferTenantOwnershipCommand(
            id,
            request.TargetUserId,
            request.PreviousOwnerUserId,
            request.DemotePreviousOwnerToRole), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Ownership transferred successfully."));
    }

    [HttpPost("{id:guid}/subscription")]
    [Authorize(Policy = Permissions.Subscriptions.Create)]
    public async Task<IActionResult> AssignSubscription(
        [FromRoute] Guid id,
        [FromBody] AssignTenantSubscriptionRequest request,
        CancellationToken ct = default)
    {
        var subscriptionId = await sender.Send(new AssignTenantSubscriptionCommand(
            id,
            request.PlanId,
            request.IsTrial,
            request.TrialDays,
            request.BillingCycle,
            request.PlanPriceId), ct);
        return Ok(ApiResponse<object>.SuccessResponse(new { id = subscriptionId }, "Subscription assigned successfully."));
    }

    [HttpPut("{id:guid}/subscription/plan")]
    [Authorize(Policy = Permissions.Subscriptions.ChangePlan)]
    public async Task<IActionResult> ChangePlan(
        [FromRoute] Guid id,
        [FromBody] ChangeTenantPlanRequest request,
        CancellationToken ct = default)
    {
        var command = new ChangeTenantPlanCommand(
            id,
            request.NewPlanId,
            request.BillingCycle,
            request.CustomDays,
            request.PlanPriceId);

        await sender.Send(command, ct);

        return Ok(ApiResponse<object>.SuccessResponse(
            null,
            "Subscription plan changed successfully."));
    }

    [HttpPost("{id:guid}/subscription/renew")]
    [Authorize(Policy = Permissions.Subscriptions.Renew)]
    public async Task<IActionResult> RenewSubscription(
        [FromRoute] Guid id,
        [FromBody] RenewTenantSubscriptionRequest? request = null,
        CancellationToken ct = default)
    {
        var command = new RenewTenantSubscriptionCommand(
            id,
            request?.BillingCycle,
            request?.CustomDays,
            request?.ExternalPaymentId,
            request?.RenewalMode ?? RenewalMode.KeepExistingTerms,
            request?.PlanPriceId,
            request?.ExpectedConcurrencyStamp);

        await sender.Send(command, ct);

        return Ok(ApiResponse<object>.SuccessResponse(
            null,
            "Subscription renewed successfully."));
    }

    [HttpPost("{id:guid}/subscription/cancel")]
    [Authorize(Policy = Permissions.Subscriptions.Cancel)]
    public async Task<IActionResult> CancelSubscription(
        [FromRoute] Guid id,
        [FromBody] CancelTenantSubscriptionRequest? request = null,
        CancellationToken ct = default)
    {
        var command = new CancelTenantSubscriptionCommand(id, request?.Reason);
        await sender.Send(command, ct);

        return Ok(ApiResponse<object>.SuccessResponse(
            null,
            "Subscription canceled successfully."));
    }
}
