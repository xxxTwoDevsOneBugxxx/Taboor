using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Users.Common;
using Taboor_Application.Features.Users.DTOs;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Users.Queries.ValidateInvitation;

public record ValidateInvitationQuery(string Token) : IRequest<InvitationValidationDto>;

public class ValidateInvitationQueryHandler(IApplicationDbContext context)
    : IRequestHandler<ValidateInvitationQuery, InvitationValidationDto>
{
    public async Task<InvitationValidationDto> Handle(ValidateInvitationQuery request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Token))
        {
            return new InvitationValidationDto(false, "invalid", null, null, null);
        }

        var tokenHash = UserDomainHelpers.HashToken(request.Token);
        var invitation = await context.UserInvitations
            .AsNoTracking()
            .Include(inv => inv.User)
            .FirstOrDefaultAsync(inv => inv.TokenHash == tokenHash, ct);

        if (invitation == null)
        {
            return new InvitationValidationDto(false, "invalid", null, null, null);
        }

        if (invitation.User.IsDeleted || invitation.User.IsCurrentlyBlocked)
        {
            return new InvitationValidationDto(false, "unavailable", null, null, null);
        }

        if (invitation.Status == InvitationStatus.Accepted || invitation.User.IsActivated)
        {
            return new InvitationValidationDto(false, "already_used", null, null, null);
        }

        if (invitation.Status == InvitationStatus.Cancelled || invitation.Status == InvitationStatus.Revoked)
        {
            return new InvitationValidationDto(false, "cancelled", null, null, null);
        }

        if (invitation.ExpiresAt <= DateTime.UtcNow)
        {
            return new InvitationValidationDto(false, "expired", invitation.InvitedEmail, invitation.User.FullName, invitation.ExpiresAt);
        }

        return new InvitationValidationDto(
            true,
            null,
            invitation.InvitedEmail,
            invitation.User.FullName,
            invitation.ExpiresAt);
    }
}
