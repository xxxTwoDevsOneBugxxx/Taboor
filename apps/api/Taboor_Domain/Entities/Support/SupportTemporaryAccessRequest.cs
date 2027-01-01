namespace Taboor_Domain.Entities.Support;

public class SupportTemporaryAccessRequest
{
    public Guid Id { get; private set; }
    public Guid TicketId { get; private set; }
    public string RequestingAgentId { get; private set; } = null!;
    public Guid TenantId { get; private set; }
    public string RequestedScopes { get; private set; } = null!;
    public string Reason { get; private set; } = null!;
    public int DurationMinutes { get; private set; }
    public TemporaryAccessStatus Status { get; private set; } = TemporaryAccessStatus.Pending;
    public DateTime RequestedAtUtc { get; private set; }
    public string? ReviewedByUserId { get; private set; }
    public DateTime? ReviewedAtUtc { get; private set; }
    public string? ReviewNote { get; private set; }
    public DateTime? ExpiresAtUtc { get; private set; }
    public string? RevokedByUserId { get; private set; }
    public DateTime? RevokedAtUtc { get; private set; }
    public string ConcurrencyStamp { get; private set; } = Guid.NewGuid().ToString("N");

    private SupportTemporaryAccessRequest() { }

    public static SupportTemporaryAccessRequest Create(
        Guid ticketId,
        string requestingAgentId,
        Guid tenantId,
        string requestedScopes,
        string reason,
        int durationMinutes,
        DateTime? utcNow = null)
    {
        return new SupportTemporaryAccessRequest
        {
            Id = Guid.NewGuid(),
            TicketId = ticketId,
            RequestingAgentId = requestingAgentId,
            TenantId = tenantId,
            RequestedScopes = requestedScopes.Trim(),
            Reason = reason.Trim(),
            DurationMinutes = Math.Clamp(durationMinutes, 30, 1440),
            Status = TemporaryAccessStatus.Pending,
            RequestedAtUtc = utcNow ?? DateTime.UtcNow,
            ConcurrencyStamp = Guid.NewGuid().ToString("N")
        };
    }

    public void Approve(string ownerUserId, DateTime utcNow, string? note = null)
    {
        if (Status != TemporaryAccessStatus.Pending)
            throw new InvalidOperationException("Only pending temporary access requests can be approved.");
        if (ownerUserId == RequestingAgentId)
            throw new InvalidOperationException("Support staff cannot approve their own temporary access requests.");

        Status = TemporaryAccessStatus.Approved;
        ReviewedByUserId = ownerUserId;
        ReviewedAtUtc = utcNow;
        ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        ExpiresAtUtc = utcNow.AddMinutes(DurationMinutes);
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Reject(string ownerUserId, DateTime utcNow, string? note = null)
    {
        if (Status != TemporaryAccessStatus.Pending)
            throw new InvalidOperationException("Only pending temporary access requests can be rejected.");

        Status = TemporaryAccessStatus.Rejected;
        ReviewedByUserId = ownerUserId;
        ReviewedAtUtc = utcNow;
        ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void Revoke(string actorUserId, DateTime utcNow, string? note = null)
    {
        if (Status is TemporaryAccessStatus.Revoked or TemporaryAccessStatus.Expired or TemporaryAccessStatus.Rejected)
            return;

        Status = TemporaryAccessStatus.Revoked;
        RevokedByUserId = actorUserId;
        RevokedAtUtc = utcNow;
        if (!string.IsNullOrWhiteSpace(note))
        {
            ReviewNote = note.Trim();
        }
        ConcurrencyStamp = Guid.NewGuid().ToString("N");
    }

    public void MarkExpired(DateTime utcNow)
    {
        if (Status == TemporaryAccessStatus.Approved && ExpiresAtUtc.HasValue && ExpiresAtUtc.Value <= utcNow)
        {
            Status = TemporaryAccessStatus.Expired;
            ConcurrencyStamp = Guid.NewGuid().ToString("N");
        }
    }

    public bool IsCurrentlyActive(DateTime utcNow) =>
        Status == TemporaryAccessStatus.Approved && ExpiresAtUtc.HasValue && ExpiresAtUtc.Value > utcNow;
}
