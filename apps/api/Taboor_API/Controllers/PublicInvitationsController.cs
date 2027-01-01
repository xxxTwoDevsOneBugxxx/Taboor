using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Taboor_Application.Common;
using Taboor_Application.Features.Users.Commands.AcceptInvitation;
using Taboor_Application.Features.Users.Commands.VerifyEmailChange;
using Taboor_Application.Features.Users.DTOs;
using Taboor_Application.Features.Users.Queries.ValidateInvitation;
using Taboor_Application.Features.Users.Requests;

namespace Taboor_API.Controllers;

[Route("api/invitations")]
[ApiController]
[AllowAnonymous]
[EnableRateLimiting("PublicTokenPolicy")]
public class PublicInvitationsController(ISender sender) : ControllerBase
{
    [HttpGet("validate")]
    public async Task<IActionResult> Validate([FromQuery] string token, CancellationToken ct = default)
    {
        var result = await sender.Send(new ValidateInvitationQuery(token), ct);
        return Ok(ApiResponse<InvitationValidationDto>.SuccessResponse(result));
    }

    [HttpPost("accept")]
    public async Task<IActionResult> Accept([FromBody] AcceptInvitationRequest request, CancellationToken ct = default)
    {
        await sender.Send(new AcceptInvitationCommand(request.Token, request.NewPassword), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Account activated successfully."));
    }

    [HttpPost("verify-email-change")]
    public async Task<IActionResult> VerifyEmailChange([FromBody] VerifyEmailChangeRequest request, CancellationToken ct = default)
    {
        await sender.Send(new VerifyEmailChangeCommand(request.Token), ct);
        return Ok(ApiResponse<object>.SuccessResponse(null, "Email address updated successfully."));
    }
}
