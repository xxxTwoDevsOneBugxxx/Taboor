namespace Taboor_Application.Common.Interfaces;

/// <summary>
/// Provides access to the current authenticated HTTP user's identity, optional requested tenant header,
/// and request metadata for audit logging and session tracking.
/// </summary>
public interface ICurrentUserService
{
    string? UserId { get; }
    string? RequestedTenantIdRaw { get; }
    bool IsAuthenticated { get; }
    string? IpAddress => null;
    string? CorrelationId => null;
    string? ClientType => null;
    string? DeviceName => null;
    string? OperatingSystem => null;
    string? Browser => null;
    string? UserAgent => null;
}
