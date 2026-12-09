namespace Taboor_Domain.Entities;

public enum InvitationStatus
{
    Pending = 1,
    Accepted = 2,
    Cancelled = 3,
    Revoked = 4
}

/// <summary>
/// Persisted single-use invitation for onboarding any platform, business, or mobile user.
/// Stores only a cryptographic hash of the raw invitation token.
/// </summary>
public class UserInvitation
{
    public Guid Id { get; private set; }

    public string UserId { get; private set; } = null!;

    public ApplicationUser User { get; private set; } = null!;

    public string InvitedEmail { get; private set; } = null!;

    public string TokenHash { get; private set; } = null!;

    public InvitationStatus Status { get; private set; }

    public DateTime ExpiresAt { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime? SentAt { get; private set; }

    public DateTime? AcceptedAt { get; private set; }

    public DateTime? CancelledAt { get; private set; }

    public string? InvitedByUserId { get; private set; }

    public string? CancelledByUserId { get; private set; }

    public bool DeliveryFailed { get; private set; }

    public string? DeliveryError { get; private set; }

    public Guid? TenantId { get; private set; }

    public TenantRole? InvitedTenantRole { get; private set; }

    private UserInvitation() { }

    public static UserInvitation Create(
        string userId,
        string invitedEmail,
        string tokenHash,
        DateTime expiresAt,
        string? invitedByUserId,
        Guid? tenantId = null,
        TenantRole? invitedTenantRole = null)
    {
        return new UserInvitation
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            InvitedEmail = invitedEmail.Trim().ToLowerInvariant(),
            TokenHash = tokenHash,
            Status = InvitationStatus.Pending,
            ExpiresAt = expiresAt,
            CreatedAt = DateTime.UtcNow,
            InvitedByUserId = invitedByUserId,
            DeliveryFailed = false,
            TenantId = tenantId,
            InvitedTenantRole = invitedTenantRole
        };
    }

    public void MarkSent()
    {
        SentAt = DateTime.UtcNow;
        DeliveryFailed = false;
        DeliveryError = null;
    }

    public void MarkDeliveryFailed(string error)
    {
        DeliveryFailed = true;
        DeliveryError = error.Length > 500 ? error[..500] : error;
    }

    public void Accept()
    {
        Status = InvitationStatus.Accepted;
        AcceptedAt = DateTime.UtcNow;
    }

    public void Cancel(string? actorUserId)
    {
        Status = InvitationStatus.Cancelled;
        CancelledAt = DateTime.UtcNow;
        CancelledByUserId = actorUserId;
    }

    public void Revoke(string? actorUserId)
    {
        Status = InvitationStatus.Revoked;
        CancelledAt = DateTime.UtcNow;
        CancelledByUserId = actorUserId;
    }
}
