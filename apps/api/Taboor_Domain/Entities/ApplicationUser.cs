using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;

namespace Taboor_Domain.Entities
{
    /// <summary>
    /// Represents an application user in the system across platform admin, business, and mobile flows.
    /// </summary>
    public class ApplicationUser : IdentityUser
    {
        public string FullName { get; set; } = string.Empty;

        public string? NationalId { get; set; }

        public string? PreferredLanguage { get; set; }

        public int NoShowCount { get; set; } = 0;

        public bool IsBlocked { get; set; } = false;

        public DateTime? BlockedAt { get; set; }

        public DateTime? BlockedUntil { get; set; }

        public string? BlockedByUserId { get; set; }

        public string? BlockReason { get; set; }

        public bool IsDeleted { get; set; } = false;

        public DateTime? DeletedAt { get; set; }

        public string? DeletedByUserId { get; set; }

        public bool IsActivated { get; set; } = true;

        public DateTime? SessionsRevokedAt { get; set; }

        public DateTime? LastLoginAt { get; set; }

        public DateTime CreatedAt { get; set; }

        public DateTime? UpdatedAt { get; set; }

        [NotMapped]
        public bool IsLocked => LockoutEnd.HasValue && LockoutEnd.Value > DateTimeOffset.UtcNow;

        [NotMapped]
        public bool IsCurrentlyBlocked =>
            IsBlocked && (!BlockedUntil.HasValue || BlockedUntil.Value > DateTime.UtcNow);

        public void UpdateProfile(
            string fullName,
            string? phoneNumber,
            string? nationalId,
            string? preferredLanguage)
        {
            FullName = fullName.Trim();
            PhoneNumber = string.IsNullOrWhiteSpace(phoneNumber) ? null : phoneNumber.Trim();
            NationalId = string.IsNullOrWhiteSpace(nationalId) ? null : nationalId.Trim();
            PreferredLanguage = string.IsNullOrWhiteSpace(preferredLanguage)
                ? PreferredLanguage
                : preferredLanguage.Trim().ToLowerInvariant();
            UpdatedAt = DateTime.UtcNow;
        }

        public void ApplyBlock(DateTime? blockedUntil, string reason, string? actorUserId)
        {
            IsBlocked = true;
            BlockedAt = DateTime.UtcNow;
            BlockedUntil = blockedUntil;
            BlockedByUserId = actorUserId;
            BlockReason = reason.Trim();
            SessionsRevokedAt = DateTime.UtcNow;
            UpdatedAt = DateTime.UtcNow;
        }

        public void ClearBlock()
        {
            IsBlocked = false;
            BlockedAt = null;
            BlockedUntil = null;
            BlockedByUserId = null;
            BlockReason = null;
            UpdatedAt = DateTime.UtcNow;
        }

        public void MarkSoftDeleted(string? actorUserId)
        {
            IsDeleted = true;
            DeletedAt = DateTime.UtcNow;
            DeletedByUserId = actorUserId;
            SessionsRevokedAt = DateTime.UtcNow;
            UpdatedAt = DateTime.UtcNow;
        }

        public void RestoreFromDeletion()
        {
            IsDeleted = false;
            DeletedAt = null;
            DeletedByUserId = null;
            UpdatedAt = DateTime.UtcNow;
        }

        public void MarkActivated()
        {
            IsActivated = true;
            EmailConfirmed = true;
            UpdatedAt = DateTime.UtcNow;
        }

        public void RecordLogin()
        {
            LastLoginAt = DateTime.UtcNow;
        }

        public void MarkAllSessionsRevoked()
        {
            SessionsRevokedAt = DateTime.UtcNow;
            UpdatedAt = DateTime.UtcNow;
        }
    }
}
