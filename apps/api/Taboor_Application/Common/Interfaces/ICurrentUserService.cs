namespace Taboor_Application.Common.Interfaces;

/// <summary>
/// Provides access to the current authenticated HTTP user's identity and optional requested tenant header.
/// </summary>
public interface ICurrentUserService
{
    string? UserId { get; }
    string? RequestedTenantIdRaw { get; }
    bool IsAuthenticated { get; }
}
