using System.ComponentModel.DataAnnotations.Schema;

namespace Taboor_Domain.Entities
{
    /// <summary>
    /// Represents a refresh token and authenticated device session issued to a user.
    /// </summary>
    public class RefreshToken
    {
        public int Id { get; set; }

        public Guid SessionId { get; set; } = Guid.NewGuid();

        public string UserId { get; set; } = string.Empty;

        public string Token { get; set; } = string.Empty;

        public DateTime Expiry { get; set; }

        public DateTime CreatedAt { get; set; }

        public DateTime LastActiveAt { get; set; } = DateTime.UtcNow;

        public bool IsRevoked { get; set; }

        public DateTime? RevokedAt { get; set; }

        public string? RevokedByUserId { get; set; }

        public string? RevocationReason { get; set; }

        public string? ClientType { get; set; }

        public string? DeviceName { get; set; }

        public string? OperatingSystem { get; set; }

        public string? Browser { get; set; }

        public string? IpAddress { get; set; }

        /// <summary>
        /// Indicates the token has already been used to obtain a new token.
        /// Used for single-use rotation and reuse (theft) detection.
        /// </summary>
        public bool IsUsed { get; set; }

        /// <summary>
        /// Preserves whether the session was initiated with Remember Me so refresh rotation
        /// cannot escalate a standard session into a remembered session.
        /// </summary>
        public bool IsRememberMe { get; set; }

        [ForeignKey("UserId")]
        public ApplicationUser User { get; set; } = null!;

        public static RefreshToken Create(string userId, string token, DateTime expiry)
        {
            return CreateSession(userId, token, expiry, Guid.NewGuid(), null, null, null, null, null);
        }

        public static RefreshToken CreateSession(
            string userId,
            string token,
            DateTime expiry,
            Guid sessionId,
            string? clientType,
            string? deviceName,
            string? operatingSystem,
            string? browser,
            string? ipAddress,
            bool isRememberMe = false)
        {
            var now = DateTime.UtcNow;
            return new RefreshToken
            {
                SessionId = sessionId,
                UserId = userId,
                Token = token,
                Expiry = expiry,
                CreatedAt = now,
                LastActiveAt = now,
                IsRevoked = false,
                IsUsed = false,
                IsRememberMe = isRememberMe,
                ClientType = clientType,
                DeviceName = deviceName,
                OperatingSystem = operatingSystem,
                Browser = browser,
                IpAddress = ipAddress
            };
        }

        public void MarkAsUsed()
        {
            IsUsed = true;
            LastActiveAt = DateTime.UtcNow;
        }

        public void Revoke(string? actorUserId = null, string? reason = null)
        {
            IsRevoked = true;
            RevokedAt = DateTime.UtcNow;
            RevokedByUserId = actorUserId;
            RevocationReason = reason;
        }
    }
}
