using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Users.Commands.AcceptInvitation;
using Taboor_Application.Features.Users.Commands.BlockUser;
using Taboor_Application.Features.Users.Commands.CreatePlatformUser;
using Taboor_Application.Features.Users.Commands.Memberships;
using Taboor_Application.Features.Users.Commands.PermanentDeleteUser;
using Taboor_Application.Features.Users.Commands.RequestUserEmailChange;
using Taboor_Application.Features.Users.Commands.UpdatePlatformUser;
using Taboor_Application.Features.Users.Commands.UpdateUserRoles;
using Taboor_Application.Features.Users.Commands.VerifyEmailChange;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Taboor_Infrastructure.Services;
using Xunit;

namespace Taboor.Tests;

public class UsersDomainAndValidatorsTests
{
    [Fact]
    public void ApplicationUser_Block_And_Unblock_Lifecycle_Works()
    {
        var user = new ApplicationUser
        {
            FullName = "Test User",
            Email = "test@taboor.com",
            UserName = "test@taboor.com"
        };

        Assert.False(user.IsBlocked);
        Assert.False(user.IsCurrentlyBlocked);

        var future = DateTime.UtcNow.AddHours(2);
        user.ApplyBlock(future, "Policy violation", "actor-1");

        Assert.True(user.IsBlocked);
        Assert.True(user.IsCurrentlyBlocked);
        Assert.Equal("Policy violation", user.BlockReason);
        Assert.Equal("actor-1", user.BlockedByUserId);
        Assert.Equal(future, user.BlockedUntil);

        // Expired block should no longer count as currently blocked
        user.ApplyBlock(DateTime.UtcNow.AddMinutes(-5), "Old block", "actor-1");
        Assert.True(user.IsBlocked);
        Assert.False(user.IsCurrentlyBlocked);

        // Indefinite block
        user.ApplyBlock(null, "Permanent ban", "actor-1");
        Assert.True(user.IsCurrentlyBlocked);
        Assert.Null(user.BlockedUntil);

        user.ClearBlock();
        Assert.False(user.IsBlocked);
        Assert.False(user.IsCurrentlyBlocked);
        Assert.Null(user.BlockReason);
        Assert.Null(user.BlockedUntil);
        Assert.Null(user.BlockedByUserId);
    }

    [Fact]
    public void ApplicationUser_SoftDelete_Restore_Activate_And_SessionRevoke_Work()
    {
        var user = new ApplicationUser
        {
            FullName = "Deleted Candidate",
            Email = "del@taboor.com",
            UserName = "del@taboor.com",
            IsActivated = false
        };
        Assert.False(user.IsActivated);

        user.MarkActivated();
        Assert.True(user.IsActivated);
        Assert.True(user.EmailConfirmed);

        user.RecordLogin();
        Assert.NotNull(user.LastLoginAt);

        user.MarkAllSessionsRevoked();
        Assert.NotNull(user.SessionsRevokedAt);

        user.MarkSoftDeleted("admin-1");
        Assert.True(user.IsDeleted);
        Assert.NotNull(user.DeletedAt);
        Assert.Equal("admin-1", user.DeletedByUserId);

        user.RestoreFromDeletion();
        Assert.False(user.IsDeleted);
        Assert.Null(user.DeletedAt);
        Assert.Null(user.DeletedByUserId);
    }

    [Fact]
    public void UserInvitation_Lifecycle_Transitions_Properly()
    {
        var pending = UserInvitation.Create("u1", "a@b.com", "hash1", DateTime.UtcNow.AddHours(24), "admin1");
        Assert.Equal(InvitationStatus.Pending, pending.Status);
        pending.MarkSent();
        Assert.NotNull(pending.SentAt);
        Assert.False(pending.DeliveryFailed);

        pending.MarkDeliveryFailed("SMTP timeout");
        Assert.True(pending.DeliveryFailed);
        Assert.Equal("SMTP timeout", pending.DeliveryError);

        pending.Accept();
        Assert.Equal(InvitationStatus.Accepted, pending.Status);
        Assert.NotNull(pending.AcceptedAt);

        var toCancel = UserInvitation.Create("u1", "a@b.com", "hash3", DateTime.UtcNow.AddHours(24), "admin1");
        toCancel.Cancel("admin1");
        Assert.Equal(InvitationStatus.Cancelled, toCancel.Status);
        Assert.NotNull(toCancel.CancelledAt);

        var toRevoke = UserInvitation.Create("u1", "a@b.com", "hash4", DateTime.UtcNow.AddHours(24), "admin1");
        toRevoke.Revoke("admin1");
        Assert.Equal(InvitationStatus.Revoked, toRevoke.Status);
    }

    [Fact]
    public void PendingEmailChange_Complete_And_Cancel_Work()
    {
        var change = PendingEmailChange.Create("u1", "old@taboor.com", "new@taboor.com", "hash", DateTime.UtcNow.AddHours(24), "admin1");
        Assert.Null(change.CompletedAt);
        Assert.Null(change.CancelledAt);

        change.Complete();
        Assert.NotNull(change.CompletedAt);

        var toCancel = PendingEmailChange.Create("u1", "old@taboor.com", "new2@taboor.com", "hash2", DateTime.UtcNow.AddHours(24), "admin1");
        toCancel.Cancel();
        Assert.NotNull(toCancel.CancelledAt);
    }

    [Fact]
    public void RefreshToken_Session_And_Revoke_Work()
    {
        var sessionId = Guid.NewGuid();
        var rt = RefreshToken.CreateSession(
            userId: "u1",
            token: "tok",
            expiry: DateTime.UtcNow.AddDays(7),
            sessionId: sessionId,
            clientType: "Web",
            deviceName: "Chrome on Windows",
            operatingSystem: "Windows",
            browser: "Chrome",
            ipAddress: "127.0.0.1");

        Assert.False(rt.IsRevoked);
        Assert.Equal(sessionId, rt.SessionId);
        Assert.Equal("Web", rt.ClientType);

        rt.Revoke("admin-1", "Blocked");
        Assert.True(rt.IsRevoked);
        Assert.NotNull(rt.RevokedAt);
        Assert.Equal("admin-1", rt.RevokedByUserId);
        Assert.Equal("Blocked", rt.RevocationReason);
    }

    [Fact]
    public async Task AuditLogService_Redacts_Sensitive_Fields_And_Saves_Snapshot()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite("DataSource=:memory:")
            .Options;

        await using var db = new ApplicationDbContext(options);
        await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();

        var actor = new ApplicationUser
        {
            FullName = "Audit Admin",
            Email = "auditadmin@taboor.com",
            UserName = "auditadmin@taboor.com"
        };
        db.ApplicationUsers.Add(actor);
        await db.SaveChangesAsync();

        var currentUser = new StubCurrentUserService
        {
            UserId = actor.Id,
            IpAddress = "10.0.0.5",
            CorrelationId = "corr-123"
        };

        var service = new AuditLogService(db, currentUser);
        await service.WriteAsync(new AuditLogEntry(
            Action: "UserCreated",
            EntityType: "User",
            EntityId: "target-1",
            TargetUserId: "target-1",
            NewValues: new Dictionary<string, object?>
            {
                ["email"] = "target@taboor.com",
                ["password"] = "SecretPassword1!",
                ["token"] = "raw-token-abc"
            },
            Metadata: new Dictionary<string, object?>
            {
                ["otp"] = "123456",
                ["note"] = "Safe note"
            }));

        var saved = await db.AuditLogs.SingleAsync();
        Assert.Equal("auditadmin@taboor.com", saved.ActorEmailSnapshot);
        Assert.Equal("Audit Admin", saved.ActorNameSnapshot);
        Assert.Equal("10.0.0.5", saved.IpAddress);
        Assert.Equal("corr-123", saved.CorrelationId);
        Assert.DoesNotContain("SecretPassword1!", saved.NewValuesJson);
        Assert.DoesNotContain("raw-token-abc", saved.NewValuesJson);
        Assert.Contains("[REDACTED]", saved.NewValuesJson);
        Assert.DoesNotContain("123456", saved.MetadataJson);
        Assert.Contains("Safe note", saved.MetadataJson);
    }

    [Fact]
    public void Validators_Reject_Invalid_Inputs_And_Accept_Valid_Inputs()
    {
        var createValidator = new CreatePlatformUserValidator();
        Assert.False(createValidator.Validate(new CreatePlatformUserCommand("", "bad-email", null, null, "fr", null)).IsValid);
        Assert.True(createValidator.Validate(new CreatePlatformUserCommand("Valid Name", "valid@taboor.com", "+201001234567", null, "en", null)).IsValid);

        var updateValidator = new UpdatePlatformUserValidator();
        Assert.False(updateValidator.Validate(new UpdatePlatformUserCommand("", "Valid Name", null, null, "en", null)).IsValid);
        Assert.True(updateValidator.Validate(new UpdatePlatformUserCommand("u1", "Valid Name", null, null, "ar", null)).IsValid);

        var rolesValidator = new UpdateUserRolesValidator();
        Assert.False(rolesValidator.Validate(new UpdateUserRolesCommand("", [])).IsValid);
        Assert.True(rolesValidator.Validate(new UpdateUserRolesCommand("u1", [])).IsValid);

        var emailValidator = new RequestUserEmailChangeValidator();
        Assert.False(emailValidator.Validate(new RequestUserEmailChangeCommand("u1", "invalid")).IsValid);
        Assert.True(emailValidator.Validate(new RequestUserEmailChangeCommand("u1", "next@taboor.com")).IsValid);

        var verifyEmailValidator = new VerifyEmailChangeValidator();
        Assert.False(verifyEmailValidator.Validate(new VerifyEmailChangeCommand("")).IsValid);
        Assert.True(verifyEmailValidator.Validate(new VerifyEmailChangeCommand("token-123")).IsValid);

        var acceptValidator = new AcceptInvitationValidator();
        Assert.False(acceptValidator.Validate(new AcceptInvitationCommand("", "StrongPass1!")).IsValid);
        Assert.False(acceptValidator.Validate(new AcceptInvitationCommand("tok", "")).IsValid);
        Assert.False(acceptValidator.Validate(new AcceptInvitationCommand("tok", new string('a', 257))).IsValid);
        Assert.True(acceptValidator.Validate(new AcceptInvitationCommand("tok", "StrongPass1!")).IsValid);

        var blockValidator = new BlockUserValidator();
        Assert.False(blockValidator.Validate(new BlockUserCommand("u1", "", null)).IsValid);
        Assert.False(blockValidator.Validate(new BlockUserCommand("u1", "Reason", DateTime.UtcNow.AddMinutes(-5))).IsValid);
        Assert.True(blockValidator.Validate(new BlockUserCommand("u1", "Reason", DateTime.UtcNow.AddHours(1))).IsValid);

        var permDeleteValidator = new PermanentDeleteUserValidator();
        Assert.False(permDeleteValidator.Validate(new PermanentDeleteUserCommand("u1", "")).IsValid);
        Assert.True(permDeleteValidator.Validate(new PermanentDeleteUserCommand("u1", "a@b.com")).IsValid);

        var addMemValidator = new AddUserMembershipValidator();
        Assert.False(addMemValidator.Validate(new AddUserMembershipCommand("", Guid.Empty, TenantRole.Staff, null)).IsValid);
        Assert.True(addMemValidator.Validate(new AddUserMembershipCommand("u1", Guid.NewGuid(), TenantRole.Admin, "Manager")).IsValid);

        var updMemValidator = new UpdateUserMembershipValidator();
        Assert.False(updMemValidator.Validate(new UpdateUserMembershipCommand("", Guid.Empty, TenantRole.Staff, null)).IsValid);
        Assert.True(updMemValidator.Validate(new UpdateUserMembershipCommand("u1", Guid.NewGuid(), TenantRole.Owner, null)).IsValid);
    }

    private sealed class StubCurrentUserService : ICurrentUserService
    {
        public string? UserId { get; init; }
        public string? Email => "auditadmin@taboor.com";
        public string? Role => "PlatformAdmin";
        public IReadOnlyList<string> Roles => ["PlatformAdmin"];
        public string? IpAddress { get; init; }
        public string? CorrelationId { get; init; }
        public string? ClientType => "Web";
        public string? DeviceName => "TestHost";
        public string? OperatingSystem => "Windows";
        public string? Browser => "Chrome";
        public string? RequestedTenantIdRaw => null;
        public bool IsAuthenticated => true;
    }
}
