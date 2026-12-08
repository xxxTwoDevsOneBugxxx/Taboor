namespace Taboor_Application.Common.Interfaces;

/// <summary>
/// Validates whether an authenticated user and optional JWT session ID ("sid") remain active
/// and unrevoked for immediate session revocation, blocking, and soft-deletion enforcement.
/// </summary>
public interface ISessionValidationService
{
    Task<bool> IsSessionValidAsync(
        string userId,
        Guid? sessionId,
        DateTime? tokenIssuedAtUtc,
        CancellationToken ct = default);

    void InvalidateUser(string userId);
}
