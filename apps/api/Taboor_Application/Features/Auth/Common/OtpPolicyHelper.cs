using System.Collections.Concurrent;
using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Localization;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Resources;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Auth.Common;

/// <summary>
/// Centralized, concurrency-safe OTP policy enforcement (resend cooldown and failed-attempt limits).
/// </summary>
public static class OtpPolicyHelper
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> OtpLocks =
        new(StringComparer.OrdinalIgnoreCase);

    public static Task<OtpResendLockScope> AcquireResendLockScopeAsync(
        IApplicationDbContext context,
        string normalizedEmail,
        OtpPurpose purpose,
        CancellationToken ct) =>
        AcquireLockScopeAsync(context, "otp_resend", normalizedEmail, purpose, ct);

    private static async Task<OtpResendLockScope> AcquireLockScopeAsync(
        IApplicationDbContext context,
        string lockPrefix,
        string normalizedEmail,
        OtpPurpose purpose,
        CancellationToken ct)
    {
        if (context is DbContext dbContext &&
            dbContext.Database.ProviderName?.Contains("SqlServer", StringComparison.OrdinalIgnoreCase) == true)
        {
            var ownsTransaction = dbContext.Database.CurrentTransaction is null;
            var transaction = ownsTransaction
                ? await context.BeginTransactionAsync(IsolationLevel.Serializable, ct)
                : dbContext.Database.CurrentTransaction!;
            try
            {
                var resource = $"{lockPrefix}:{(int)purpose}:{normalizedEmail}";
                if (resource.Length > 255)
                {
                    resource = resource[..255];
                }

                var connection = dbContext.Database.GetDbConnection();
                if (connection.State != ConnectionState.Open)
                {
                    await connection.OpenAsync(ct);
                }

                await using var cmd = connection.CreateCommand();
                cmd.Transaction = transaction.GetDbTransaction();
                cmd.CommandText = "DECLARE @result INT; EXEC @result = sp_getapplock @Resource = @res, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000; SELECT @result;";

                var param = cmd.CreateParameter();
                param.ParameterName = "@res";
                param.Value = resource;
                cmd.Parameters.Add(param);

                var lockResult = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct));
                if (lockResult < 0)
                {
                    throw AppException.TooManyRequests(
                        "Please wait before requesting another verification code.",
                        retryAfterSeconds: 5,
                        errorCode: "OTP_RESEND_COOLDOWN");
                }

                return new OtpResendLockScope(ownsTransaction ? transaction : null);
            }
            catch
            {
                if (ownsTransaction)
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                    await transaction.DisposeAsync();
                }

                throw;
            }
        }

        var key = $"{lockPrefix}:{purpose}:{normalizedEmail}";
        var gate = OtpLocks.GetOrAdd(key, static _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        return new OtpResendLockScope(gate);
    }

    public sealed class OtpResendLockScope : IAsyncDisposable
    {
        private readonly SemaphoreSlim? _gate;
        private readonly IDbContextTransaction? _transaction;
        private bool _completed;

        internal OtpResendLockScope(SemaphoreSlim gate) => _gate = gate;

        internal OtpResendLockScope(IDbContextTransaction? transaction) => _transaction = transaction;

        public async Task CompleteAsync(CancellationToken ct = default)
        {
            if (_transaction is not null && !_completed)
            {
                await _transaction.CommitAsync(ct);
                _completed = true;
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_transaction is not null)
            {
                if (!_completed)
                {
                    await _transaction.RollbackAsync(CancellationToken.None);
                }

                await _transaction.DisposeAsync();
            }

            _gate?.Release();
        }
    }
    public static async Task EnforceResendCooldownAsync(
        IApplicationDbContext context,
        string normalizedEmail,
        OtpPurpose purpose,
        int cooldownSeconds,
        IStringLocalizer<SettingsResources>? localizer,
        CancellationToken ct)
    {
        if (cooldownSeconds <= 0)
        {
            return;
        }

        var latestCreatedAt = await context.OtpCodes
            .AsNoTracking()
            .Where(o => o.Email == normalizedEmail && o.Purpose == purpose)
            .OrderByDescending(o => o.CreatedAt)
            .ThenByDescending(o => o.Id)
            .Select(o => (DateTime?)o.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (!latestCreatedAt.HasValue)
        {
            return;
        }

        var elapsedSeconds = (DateTime.UtcNow - latestCreatedAt.Value).TotalSeconds;
        if (elapsedSeconds < cooldownSeconds)
        {
            var retryAfter = Math.Max(1, (int)Math.Ceiling(cooldownSeconds - elapsedSeconds));
            var message = localizer is not null
                ? localizer["Authentication.Runtime.OtpResendCooldown", retryAfter].Value
                : $"Please wait {retryAfter} seconds before requesting another verification code.";
            throw AppException.TooManyRequests(message, retryAfter, "OTP_RESEND_COOLDOWN");
        }
    }

    public static async Task VerifyOtpCodeAsync(
        IApplicationDbContext context,
        string normalizedEmail,
        string submittedCode,
        OtpPurpose purpose,
        int maxVerificationAttempts,
        int verifiedWindowMinutes,
        IStringLocalizer<SettingsResources>? localizer,
        string fallbackInvalidMessage,
        CancellationToken ct)
    {
        await using var verifyLock = await AcquireLockScopeAsync(
            context,
            "otp_verify",
            normalizedEmail,
            purpose,
            ct);

        var now = DateTime.UtcNow;
        var invalidMessage = localizer is not null
            ? localizer["Authentication.Runtime.OtpInvalidOrExpired"].Value
            : fallbackInvalidMessage;

        var activeOtp = await context.OtpCodes
            .AsNoTracking()
            .Where(o =>
                o.Email == normalizedEmail &&
                o.Purpose == purpose &&
                !o.IsUsed &&
                !o.IsVerified &&
                o.ExpiresAt > now)
            .OrderByDescending(o => o.CreatedAt)
            .ThenByDescending(o => o.Id)
            .Select(o => new { o.Id, o.Code, o.FailedAttempts })
            .FirstOrDefaultAsync(ct);

        if (activeOtp is null)
        {
            throw AppException.Validation(invalidMessage);
        }

        if (maxVerificationAttempts > 0 && activeOtp.FailedAttempts >= maxVerificationAttempts)
        {
            await context.OtpCodes
                .Where(o => o.Id == activeOtp.Id && !o.IsUsed)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.IsUsed, true), ct);
            await verifyLock.CompleteAsync(ct);
            throw AppException.Validation(invalidMessage);
        }

        if (string.Equals(activeOtp.Code, submittedCode, StringComparison.Ordinal))
        {
            var newExpiry = now.AddMinutes(verifiedWindowMinutes);
            var updated = await context.OtpCodes
                .Where(o =>
                    o.Id == activeOtp.Id &&
                    !o.IsUsed &&
                    !o.IsVerified &&
                    o.ExpiresAt > now &&
                    (maxVerificationAttempts == 0 || o.FailedAttempts < maxVerificationAttempts))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.IsVerified, true)
                    .SetProperty(o => o.ExpiresAt, newExpiry)
                    .SetProperty(o => o.LastAttemptAtUtc, now), ct);

            if (updated == 0)
            {
                throw AppException.Validation(invalidMessage);
            }

            await verifyLock.CompleteAsync(ct);
            return;
        }

        // Wrong code: atomically increment failed attempts and invalidate if limit reached.
        if (maxVerificationAttempts > 0)
        {
            await context.OtpCodes
                .Where(o =>
                    o.Id == activeOtp.Id &&
                    !o.IsUsed &&
                    !o.IsVerified &&
                    o.ExpiresAt > now)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.FailedAttempts, o => o.FailedAttempts + 1)
                    .SetProperty(o => o.LastAttemptAtUtc, now)
                    .SetProperty(o => o.IsUsed, o => o.FailedAttempts + 1 >= maxVerificationAttempts), ct);
        }
        else
        {
            await context.OtpCodes
                .Where(o =>
                    o.Id == activeOtp.Id &&
                    !o.IsUsed &&
                    !o.IsVerified &&
                    o.ExpiresAt > now)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.FailedAttempts, o => o.FailedAttempts + 1)
                    .SetProperty(o => o.LastAttemptAtUtc, now), ct);
        }

        await verifyLock.CompleteAsync(ct);
        throw AppException.Validation(invalidMessage);
    }
}
