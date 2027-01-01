namespace Taboor_Domain.Entities;

/// <summary>
/// Stores securely hashed historical passwords per user to enforce optional password reuse prevention.
/// Plaintext passwords are never stored.
/// </summary>
public class UserPasswordHistory
{
    public Guid Id { get; private set; }
    public string UserId { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }

    public ApplicationUser User { get; private set; } = null!;

    private UserPasswordHistory() { }

    public static UserPasswordHistory Create(string userId, string passwordHash, DateTime? createdAtUtc = null)
    {
        return new UserPasswordHistory
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            PasswordHash = passwordHash,
            CreatedAtUtc = createdAtUtc ?? DateTime.UtcNow
        };
    }
}
