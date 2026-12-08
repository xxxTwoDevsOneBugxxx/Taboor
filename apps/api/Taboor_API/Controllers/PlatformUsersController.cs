using System.Net;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Users.Commands.AdminResetPassword;
using Taboor_Application.Features.Users.Commands.BlockUser;
using Taboor_Application.Features.Users.Commands.CancelUserInvitation;
using Taboor_Application.Features.Users.Commands.CreatePlatformUser;
using Taboor_Application.Features.Users.Commands.Memberships;
using Taboor_Application.Features.Users.Commands.PermanentDeleteUser;
using Taboor_Application.Features.Users.Commands.RequestUserEmailChange;
using Taboor_Application.Features.Users.Commands.ResendUserInvitation;
using Taboor_Application.Features.Users.Commands.RestoreUser;
using Taboor_Application.Features.Users.Commands.RevokeAllUserSessions;
using Taboor_Application.Features.Users.Commands.RevokeUserSession;
using Taboor_Application.Features.Users.Commands.SoftDeleteUser;
using Taboor_Application.Features.Users.Commands.UnblockUser;
using Taboor_Application.Features.Users.Commands.UpdatePlatformUser;
using Taboor_Application.Features.Users.Commands.UpdateUserRoles;
using Taboor_Application.Features.Users.DTOs;
using Taboor_Application.Features.Users.Queries.GetBusinessLookup;
using Taboor_Application.Features.Users.Queries.GetPermanentDeleteEligibility;
using Taboor_Application.Features.Users.Queries.GetPlatformUserById;
using Taboor_Application.Features.Users.Queries.GetPlatformUsers;
using Taboor_Application.Features.Users.Queries.GetUserActivity;
using Taboor_Application.Features.Users.Queries.GetUserSessions;
using Taboor_Application.Features.Users.Queries.GetUsersSummary;
using Taboor_Application.Features.Users.Requests;

namespace Taboor_API.Controllers;

[Route("api/platform/users")]
[ApiController]
public class PlatformUsersController(ISender sender) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = Permissions.Users.View)]
    public async Task<IActionResult> GetAll(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? search = null,
        [FromQuery] UserAccountStatus? status = null,
        [FromQuery] string[]? roleIds = null,
        [FromQuery] bool? emailConfirmed = null,
        [FromQuery] string? sortBy = "createdAt",
        [FromQuery] bool sortDescending = true,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetPlatformUsersQuery(pageNumber, pageSize, search, status, roleIds, emailConfirmed, false, sortBy, sortDescending),
            ct);

        return Ok(ApiResponse<IReadOnlyList<UserListItemDto>>.PagedSuccess(
            result.Items,
            result.PageNumber,
            result.PageSize,
            result.TotalCount));
    }

    [HttpGet("deleted")]
    [Authorize(Policy = Permissions.Users.ViewDeleted)]
    public async Task<IActionResult> GetDeleted(
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? search = null,
        [FromQuery] string[]? roleIds = null,
        [FromQuery] bool? emailConfirmed = null,
        [FromQuery] string? sortBy = "deletedAt",
        [FromQuery] bool sortDescending = true,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetPlatformUsersQuery(pageNumber, pageSize, search, null, roleIds, emailConfirmed, true, sortBy, sortDescending),
            ct);

        return Ok(ApiResponse<IReadOnlyList<UserListItemDto>>.PagedSuccess(
            result.Items,
            result.PageNumber,
            result.PageSize,
            result.TotalCount));
    }

    [HttpGet("summary")]
    [Authorize(Policy = Permissions.Users.View)]
    public async Task<IActionResult> GetSummary(CancellationToken ct = default)
    {
        var summary = await sender.Send(new GetUsersSummaryQuery(), ct);
        return Ok(ApiResponse<UsersSummaryDto>.SuccessResponse(summary));
    }

    [HttpGet("tenants-lookup")]
    [Authorize(Policy = Permissions.Users.ManageMemberships)]
    public async Task<IActionResult> GetTenantsLookup([FromQuery] string? search = null, CancellationToken ct = default)
    {
        var tenants = await sender.Send(new GetBusinessLookupQuery(search), ct);
        return Ok(ApiResponse<IReadOnlyList<TenantLookupDto>>.SuccessResponse(tenants));
    }

    [HttpGet("{id}")]
    [Authorize(Policy = Permissions.Users.View)]
    public async Task<IActionResult> GetById([FromRoute] string id, CancellationToken ct = default)
    {
        var user = await sender.Send(new GetPlatformUserByIdQuery(id), ct);
        return Ok(ApiResponse<UserDetailDto>.SuccessResponse(user));
    }

    [HttpPost]
    [Authorize(Policy = Permissions.Users.Create)]
    public async Task<IActionResult> Create([FromBody] CreatePlatformUserRequest request, CancellationToken ct = default)
    {
        var result = await sender.Send(
            new CreatePlatformUserCommand(
                request.FullName,
                request.Email,
                request.PhoneNumber,
                request.NationalId,
                request.PreferredLanguage,
                request.RoleIds),
            ct);

        return CreatedAtAction(
            nameof(GetById),
            new { id = result.User.Id },
            ApiResponse<CreateUserResultDto>.SuccessResponse(result, "User created successfully.", HttpStatusCode.Created));
    }

    [HttpPut("{id}")]
    [Authorize(Policy = Permissions.Users.Edit)]
    public async Task<IActionResult> Update(
        [FromRoute] string id,
        [FromBody] UpdatePlatformUserRequest request,
        CancellationToken ct = default)
    {
        var user = await sender.Send(
            new UpdatePlatformUserCommand(
                id,
                request.FullName,
                request.PhoneNumber,
                request.NationalId,
                request.PreferredLanguage,
                request.RoleIds),
            ct);

        return Ok(ApiResponse<UserDetailDto>.SuccessResponse(user, "User updated successfully."));
    }

    [HttpPut("{id}/roles")]
    [Authorize(Policy = Permissions.Users.ManageRoles)]
    public async Task<IActionResult> UpdateRoles(
        [FromRoute] string id,
        [FromBody] UpdateUserRolesRequest request,
        CancellationToken ct = default)
    {
        var roles = await sender.Send(new UpdateUserRolesCommand(id, request.RoleIds), ct);
        return Ok(ApiResponse<IReadOnlyList<UserRoleSummaryDto>>.SuccessResponse(roles, "User roles updated successfully."));
    }

    [HttpPost("{id}/email-change")]
    [Authorize(Policy = Permissions.Users.ChangeEmail)]
    public async Task<IActionResult> RequestEmailChange(
        [FromRoute] string id,
        [FromBody] RequestUserEmailChangeRequest request,
        CancellationToken ct = default)
    {
        await sender.Send(new RequestUserEmailChangeCommand(id, request.NewEmail), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Email change processed."));
    }

    [HttpPost("{id}/invitation/resend")]
    [Authorize(Policy = Permissions.Users.ResendInvitation)]
    public async Task<IActionResult> ResendInvitation([FromRoute] string id, CancellationToken ct = default)
    {
        var result = await sender.Send(new ResendUserInvitationCommand(id), ct);
        return Ok(ApiResponse<CreateUserResultDto>.SuccessResponse(result, "Invitation processed."));
    }

    [HttpPost("{id}/invitation/cancel")]
    [Authorize(Policy = Permissions.Users.CancelInvitation)]
    public async Task<IActionResult> CancelInvitation([FromRoute] string id, CancellationToken ct = default)
    {
        await sender.Send(new CancelUserInvitationCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Invitation cancelled."));
    }

    [HttpPost("{id}/block")]
    [Authorize(Policy = Permissions.Users.Block)]
    public async Task<IActionResult> Block(
        [FromRoute] string id,
        [FromBody] BlockUserRequest request,
        CancellationToken ct = default)
    {
        await sender.Send(new BlockUserCommand(id, request.Reason, request.BlockedUntil), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "User blocked."));
    }

    [HttpPost("{id}/unblock")]
    [Authorize(Policy = Permissions.Users.Unblock)]
    public async Task<IActionResult> Unblock([FromRoute] string id, CancellationToken ct = default)
    {
        await sender.Send(new UnblockUserCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "User unblocked."));
    }

    [HttpPost("{id}/reset-password")]
    [Authorize(Policy = Permissions.Users.ResetPassword)]
    public async Task<IActionResult> ResetPassword([FromRoute] string id, CancellationToken ct = default)
    {
        await sender.Send(new AdminResetPasswordCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Password reset instructions sent."));
    }

    [HttpDelete("{id}")]
    [Authorize(Policy = Permissions.Users.Delete)]
    public async Task<IActionResult> SoftDelete([FromRoute] string id, CancellationToken ct = default)
    {
        await sender.Send(new SoftDeleteUserCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "User soft-deleted."));
    }

    [HttpPost("{id}/restore")]
    [Authorize(Policy = Permissions.Users.Restore)]
    public async Task<IActionResult> Restore([FromRoute] string id, CancellationToken ct = default)
    {
        await sender.Send(new RestoreUserCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "User restored."));
    }

    [HttpGet("{id}/permanent-delete-eligibility")]
    [Authorize(Policy = Permissions.Users.PermanentDelete)]
    public async Task<IActionResult> GetPermanentDeleteEligibility([FromRoute] string id, CancellationToken ct = default)
    {
        var eligibility = await sender.Send(new GetPermanentDeleteEligibilityQuery(id), ct);
        return Ok(ApiResponse<PermanentDeleteEligibilityDto>.SuccessResponse(eligibility));
    }

    [HttpPost("{id}/permanent-delete")]
    [Authorize(Policy = Permissions.Users.PermanentDelete)]
    public async Task<IActionResult> PermanentDelete(
        [FromRoute] string id,
        [FromBody] PermanentDeleteUserRequest request,
        CancellationToken ct = default)
    {
        await sender.Send(new PermanentDeleteUserCommand(id, request.ConfirmEmail), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "User permanently deleted."));
    }

    [HttpGet("{id}/sessions")]
    [Authorize(Policy = Permissions.Users.ViewSessions)]
    public async Task<IActionResult> GetSessions([FromRoute] string id, CancellationToken ct = default)
    {
        var sessions = await sender.Send(new GetUserSessionsQuery(id), ct);
        return Ok(ApiResponse<IReadOnlyList<UserSessionDto>>.SuccessResponse(sessions));
    }

    [HttpDelete("{id}/sessions/{sessionId:guid}")]
    [Authorize(Policy = Permissions.Users.RevokeSessions)]
    public async Task<IActionResult> RevokeSession(
        [FromRoute] string id,
        [FromRoute] Guid sessionId,
        CancellationToken ct = default)
    {
        await sender.Send(new RevokeUserSessionCommand(id, sessionId), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Session revoked."));
    }

    [HttpDelete("{id}/sessions")]
    [Authorize(Policy = Permissions.Users.RevokeSessions)]
    public async Task<IActionResult> RevokeAllSessions([FromRoute] string id, CancellationToken ct = default)
    {
        await sender.Send(new RevokeAllUserSessionsCommand(id), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "All sessions revoked."));
    }

    [HttpGet("{id}/activity")]
    [Authorize(Policy = Permissions.Users.ViewActivity)]
    public async Task<IActionResult> GetActivity(
        [FromRoute] string id,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetUserActivityQuery(id, pageNumber, pageSize), ct);
        return Ok(ApiResponse<IReadOnlyList<UserAuditLogDto>>.PagedSuccess(
            result.Items,
            result.PageNumber,
            result.PageSize,
            result.TotalCount));
    }

    [HttpPost("{id}/memberships")]
    [Authorize(Policy = Permissions.Users.ManageMemberships)]
    public async Task<IActionResult> AddMembership(
        [FromRoute] string id,
        [FromBody] AddUserMembershipRequest request,
        CancellationToken ct = default)
    {
        var membership = await sender.Send(
            new AddUserMembershipCommand(id, request.TenantId, request.Role, request.JobTitle),
            ct);
        return Ok(ApiResponse<UserMembershipSummaryDto>.SuccessResponse(membership, "Membership added."));
    }

    [HttpPut("{id}/memberships/{membershipId:guid}")]
    [Authorize(Policy = Permissions.Users.ManageMemberships)]
    public async Task<IActionResult> UpdateMembership(
        [FromRoute] string id,
        [FromRoute] Guid membershipId,
        [FromBody] UpdateUserMembershipRequest request,
        CancellationToken ct = default)
    {
        var membership = await sender.Send(
            new UpdateUserMembershipCommand(id, membershipId, request.Role, request.JobTitle),
            ct);
        return Ok(ApiResponse<UserMembershipSummaryDto>.SuccessResponse(membership, "Membership updated."));
    }

    [HttpDelete("{id}/memberships/{membershipId:guid}")]
    [Authorize(Policy = Permissions.Users.ManageMemberships)]
    public async Task<IActionResult> RemoveMembership(
        [FromRoute] string id,
        [FromRoute] Guid membershipId,
        CancellationToken ct = default)
    {
        await sender.Send(new RemoveUserMembershipCommand(id, membershipId), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Membership removed."));
    }
}
