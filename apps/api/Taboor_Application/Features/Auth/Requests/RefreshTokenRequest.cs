namespace Taboor_Application.Features.Auth.Requests;

/// <summary>
/// Optional HTTP request body payload for refreshing an access token.
/// Web clients authenticate via the HttpOnly refresh cookie and may send an empty body.
/// </summary>
public record RefreshTokenRequest(
    string? RefreshToken = null,
    string? AccessToken = null
);
