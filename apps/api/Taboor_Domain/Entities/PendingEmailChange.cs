namespace Taboor_Domain.Entities;

/// <summary>
/// Persisted single-use verification record for secure email changes on active accounts.
/// Stores only a cryptographic hash of the verification token.
/// </summary>
public class PendingEmailChange
{
    public Guid Id { get; private set; }

    public string UserId { get; private set; } = null!;

    public ApplicationUser User { get; private set; } = null!;

    public string CurrentEmail { get; private set; } = null!;

    public string NewEmail { get; private set; } = null!;

    public string TokenHash { get; private set; } = null!;

    public DateTime ExpiresAt { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public DateTime? CompletedAt { get; private set; }

    public DateTime? CancelledAt { get; private set; }

    public string? RequestedByUserId { get; private set; }

    private PendingEmailChange() { }

    public static PendingEmailChange Create(
        string userId,
        string currentEmail,
        string newEmail,
        string tokenHash,
        DateTime expiresAt,
        string? requestedByUserId)
    {
        return new PendingEmailChange
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            CurrentEmail = currentEmail.Trim().ToLowerInvariant(),
            NewEmail = newEmail.Trim().ToLowerInvariant(),
            TokenHash = tokenHash,
            ExpiresAt = expiresAt,
            CreatedAt = DateTime.UtcNow,
            RequestedByUserId = requestedByUserId
        };
    }

    public void Complete()
    {
        CompletedAt = DateTime.UtcNow;
    }

    public void Cancel()
    {
        CancelledAt = DateTime.UtcNow;
    }
}
