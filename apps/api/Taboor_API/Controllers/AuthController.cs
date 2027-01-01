using MediatR;
using Taboor_Application.Common;
using Taboor_Application.Features.Auth.Commands.Login;
using Taboor_Application.Features.Auth.Commands.Register;
using Taboor_Application.Features.Auth.Commands.RefreshToken;
using Taboor_Application.Features.Auth.Requests;
using Taboor_Application.Features.Auth.Commands.RevokeToken;
using Taboor_Application.Features.Auth.Commands.LogoutWeb;
using Taboor_Application.Features.Auth.Commands.SendVerificationCode;
using Taboor_Application.Features.Auth.Commands.VerifyEmail;
using Taboor_Application.Features.Auth.Commands.ForgotPassword;
using Taboor_Application.Features.Auth.Commands.VerifyResetCode;
using Taboor_Application.Features.Auth.Commands.ResetPassword;
using Taboor_Application.Features.Auth.Commands.ExternalLoginCallback;
using Taboor_Application.Features.Auth.Commands.ExternalLoginConfirmation;
using Taboor_Application.Features.Auth.Commands.GoogleMobileLogin;
using Taboor_Application.Features.Auth.Commands.FacebookMobileLogin;
using Microsoft.AspNetCore.Identity;
using Taboor_Domain.Entities;
using Taboor_Application.Features.Auth.DTOs;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Taboor_API.Controllers
{
    /// <summary>
    /// Controller for handling authentication operations including login, registration,
    /// OTP email verification, token refresh, and external login (Google/Facebook).
    /// </summary>
    [Route("api/[Controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private const string RefreshTokenCookieName = "refreshToken";
        private const string XsrfCookieName = "XSRF-TOKEN";
        private const string XsrfHeaderName = "X-XSRF-TOKEN";
        private const string ClientTypeHeader = "X-Client-Type";
        private const string WebClientType = "web";

        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly IAntiforgery _antiforgery;
        private readonly ISender _sender;
        private readonly ILogger<AuthController> _logger;

        public AuthController(
            SignInManager<ApplicationUser> signInManager,
            IAntiforgery antiforgery,
            ISender sender,
            ILogger<AuthController> logger)
        {
            _signInManager = signInManager ?? throw new ArgumentNullException(nameof(signInManager));
            _antiforgery = antiforgery ?? throw new ArgumentNullException(nameof(antiforgery));
            _sender = sender ?? throw new ArgumentNullException(nameof(sender));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        /// <summary>
        /// Determines whether the current request comes from the web dashboard client.
        /// Absence of the header (or any other value) is treated as the mobile flow.
        /// </summary>
        private bool IsWebClient() => Request.Headers[ClientTypeHeader] == WebClientType;

        /// <summary>
        /// Sets the HttpOnly refresh-token cookie for web clients.
        /// </summary>
        private void SetRefreshTokenCookie(string refreshToken, DateTime? expiresUtc = null)
        {
            // Remove any legacy cookie at a broader path first so it can't
            // accumulate alongside the canonical one and resurrect a session.
            Response.Cookies.Delete(RefreshTokenCookieName, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.None,
                Path = "/api"
            });

            Response.Cookies.Append(RefreshTokenCookieName, refreshToken, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.None,
                Path = "/api/Auth",
                Expires = expiresUtc.HasValue
                    ? new DateTimeOffset(DateTime.SpecifyKind(expiresUtc.Value, DateTimeKind.Utc))
                    : DateTimeOffset.UtcNow.AddDays(7)
            });
        }

        /// <summary>
        /// Clears the HttpOnly refresh-token cookie for web clients.
        /// </summary>
        private void ClearRefreshTokenCookie()
        {
            Response.Cookies.Delete(RefreshTokenCookieName, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.None,
                Path = "/api/Auth"
            });

            // Also clear any legacy cookie set at the broader path so logout
            // can't be undone by a surviving cookie.
            Response.Cookies.Delete(RefreshTokenCookieName, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.None,
                Path = "/api"
            });
        }

        /// <summary>
        /// Validates the anti-forgery token for state-changing web requests (refresh/revoke).
        /// </summary>
        private async Task<bool> ValidateCsrfTokenAsync()
        {
            try
            {
                await _antiforgery.ValidateRequestAsync(HttpContext);
                return true;
            }
            catch (AntiforgeryValidationException)
            {
                _logger.LogWarning("Anti-forgery token validation failed");
                return false;
            }
        }

        #region Authentication Endpoints

        /// <summary>
        /// Authenticates a user and returns access and refresh tokens.
        /// </summary>
        [HttpPost("Login")]
        public async Task<IActionResult> Login([FromBody] LoginCommand command, CancellationToken ct)
        {
            _logger.LogInformation("Login attempt for email: {Email}", command.Email);

            var response = await _sender.Send(command, ct);

            if (IsWebClient())
            {
                SetRefreshTokenCookie(response.RefreshToken!, response.RefreshTokenExpiry);
                var webResponse = response with { RefreshToken = null };
                return Ok(ApiResponse<LoginResponseDto>.SuccessResponse(webResponse, "Login successful"));
            }

            return Ok(ApiResponse<LoginResponseDto>.SuccessResponse(response, "Login successful"));
        }

        /// <summary>
        /// Refreshes an access token using a valid refresh token.
        /// </summary>
        [HttpPost("refresh")]
        public async Task<IActionResult> RefreshToken([FromBody] RefreshTokenRequest? request = null, CancellationToken ct = default)
        {
            _logger.LogInformation("Refresh token request received");

            var isWebClient = IsWebClient();

            // Web clients authenticate via the HttpOnly cookie and must pass CSRF validation.
            if (isWebClient && !await ValidateCsrfTokenAsync())
            {
                return BadRequest(ApiResponse<object>.FailResponse("Invalid CSRF token"));
            }

            var incomingRefreshToken = isWebClient
                ? Request.Cookies[RefreshTokenCookieName]
                : request?.RefreshToken;

            if (string.IsNullOrEmpty(incomingRefreshToken))
            {
                return Unauthorized(ApiResponse<object>.FailResponse("Refresh token missing"));
            }

            var command = new RefreshTokenCommand(incomingRefreshToken, request?.AccessToken);
            var result = await _sender.Send(command, ct);

            _logger.LogInformation("Token refresh successful");

            if (isWebClient)
            {
                SetRefreshTokenCookie(result.RefreshToken!, result.RefreshTokenExpiry);
                result = result with { RefreshToken = null };
            }

            return Ok(ApiResponse<TokenResponseDto>.SuccessResponse(result, "Token refreshed successfully"));
        }

        /// <summary>
        /// Revokes a refresh token for the authenticated user.
        /// </summary>
        [HttpPost("revoke")]
        [Authorize]
        public async Task<IActionResult> RevokeToken([FromBody] string? refreshToken, CancellationToken ct)
        {
            _logger.LogInformation("Revoke token request received");

            var isWebClient = IsWebClient();

            // Web clients authenticate via the HttpOnly cookie and must pass CSRF validation.
            if (isWebClient && !await ValidateCsrfTokenAsync())
            {
                return BadRequest(ApiResponse<object>.FailResponse("Invalid CSRF token"));
            }

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
            {
                return Unauthorized(ApiResponse<object>.FailResponse("User not authenticated"));
            }

            var incomingRefreshToken = isWebClient
                ? Request.Cookies[RefreshTokenCookieName]
                : refreshToken;

            if (string.IsNullOrEmpty(incomingRefreshToken))
            {
                return BadRequest(ApiResponse<object>.FailResponse("Refresh token is required"));
            }

            await _sender.Send(new RevokeTokenCommand(userId, incomingRefreshToken), ct);

            if (isWebClient)
            {
                ClearRefreshTokenCookie();
            }

            _logger.LogInformation("Refresh token revoked successfully for user {UserId}", userId);
            return Ok(ApiResponse<object>.SuccessResponse(new { message = "Token revoked successfully" }, "Token revoked"));
        }

        /// <summary>
        /// Web logout: clears the HttpOnly refresh-token cookie and revokes the token by
        /// looking it up from the cookie alone.
        /// </summary>
        [HttpPost("logout")]
        public async Task<IActionResult> LogoutWeb(CancellationToken ct)
        {
            var incomingRefreshToken = Request.Cookies[RefreshTokenCookieName];

            if (!string.IsNullOrEmpty(incomingRefreshToken))
            {
                await _sender.Send(new LogoutWebCommand(incomingRefreshToken), ct);
            }

            ClearRefreshTokenCookie();

            _logger.LogInformation("Web logout completed");
            return Ok(ApiResponse<object>.SuccessResponse(new { message = "Logged out successfully" }, "Logged out"));
        }

        /// <summary>
        /// Returns an anti-forgery request token for web clients (double-submit cookie pattern).
        /// The response also sets a non-HttpOnly XSRF-TOKEN cookie that the frontend must echo back
        /// in the X-XSRF-TOKEN header on state-changing requests (refresh/revoke).
        /// </summary>
        [HttpGet("csrf-token")]
        public IActionResult GetCsrfToken()
        {
            var tokens = _antiforgery.GetAndStoreTokens(HttpContext);
            return Ok(ApiResponse<object>.SuccessResponse(
                new { csrfToken = tokens.RequestToken },
                "CSRF token generated"));
        }

        #endregion

        #region Forgot Password Endpoints

        /// <summary>
        /// Initiates the forgot password process by sending a reset code to the user email.
        /// </summary>
        [HttpPost("forgot-password")]
        public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordCommand command, CancellationToken ct)
        {
            _logger.LogInformation("Forgot password request for email: {Email}", command.Email);

            await _sender.Send(command, ct);

            return Ok(ApiResponse<object>.SuccessResponse(
                "If this email is registered, a reset code has been sent to it.",
                "Reset code sent"));
        }

        /// <summary>
        /// Verifies the password reset code.
        /// </summary>
        [HttpPost("verify-reset-code")]
        public async Task<IActionResult> VerifyResetCode([FromBody] VerifyResetCodeCommand command, CancellationToken ct)
        {
            _logger.LogInformation("Reset code verification for email: {Email}", command.Email);

            await _sender.Send(command, ct);

            return Ok(ApiResponse<object>.SuccessResponse(null, "Code verified. You can now reset your password."));
        }

        /// <summary>
        /// Resets the user's password using a verified reset code.
        /// </summary>
        [HttpPost("reset-password")]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordCommand command, CancellationToken ct)
        {
            _logger.LogInformation("Password reset for email: {Email}", command.Email);

            await _sender.Send(command, ct);

            return Ok(ApiResponse<object>.SuccessResponse(null, "Password reset successfully. You can now log in."));
        }

        #endregion

        #region Registration Endpoints

        /// <summary>
        /// Registers a new user (requires OTP email verification first).
        /// </summary>
        [HttpPost("Register")]
        public async Task<IActionResult> Register([FromBody] RegisterCommand command, CancellationToken ct)
        {
            _logger.LogInformation("Registration attempt for email: {Email}", command.Email);

            var user = await _sender.Send(command, ct);

            return Ok(ApiResponse<UserDto>.SuccessResponse(user, "Registration successful"));
        }

        #endregion

        #region Email Verification (OTP) Endpoints

        /// <summary>
        /// Verifies a user's email using an OTP code.
        /// </summary>
        [HttpPost("verify-email")]
        public async Task<IActionResult> VerifyEmail([FromBody] VerifyEmailCommand command, CancellationToken ct)
        {
            _logger.LogInformation("Email verification attempt for email: {Email}", command.Email);

            await _sender.Send(command, ct);

            return Ok(ApiResponse<object>.SuccessResponse(null, "Email confirmed successfully."));
        }

        /// <summary>
        /// Sends an OTP verification code to the specified email.
        /// </summary>
        [HttpPost("send-code")]
        public async Task<IActionResult> SendVerificationCodeAsync([FromBody] SendVerificationCodeCommand command, CancellationToken ct)
        {
            _logger.LogInformation("Send verification code request for email: {Email}", command.Email);

            await _sender.Send(command, ct);

            return Ok(ApiResponse<object>.SuccessResponse(null, "Verification code sent to your email."));
        }

        #endregion

        #region External Authentication Endpoints

        /// <summary>
        /// Initiates external authentication with the specified provider (Google/Facebook).
        /// </summary>
        [HttpGet("ExternalLogin")]
        public async Task<IActionResult> ExternalLogin(
            [FromQuery] string provider,
            [FromQuery] string? returnUrl = null,
            [FromServices] Taboor_Application.Features.Settings.Services.IPlatformSettingsService? platformSettingsService = null,
            [FromServices] Taboor_Application.Features.Settings.Authentication.IAuthenticationPolicyService? authPolicyService = null,
            [FromServices] Microsoft.Extensions.Localization.IStringLocalizer<Taboor_Application.Resources.SettingsResources>? settingsLocalizer = null,
            CancellationToken ct = default)
        {
            _logger.LogInformation("External login initiated with provider: {Provider}", provider);

            if (string.IsNullOrEmpty(provider))
            {
                return BadRequest(ApiResponse<object>.FailResponse("Provider is required"));
            }

            if (platformSettingsService is not null)
            {
                var authSettings = await Taboor_Application.Features.Settings.Authentication.AuthenticationPlatformSettingsExtensions
                    .GetAuthenticationSettingsAsync(platformSettingsService, ct);
                var providerStatus = authPolicyService?.GetProviderStatus();

                if (string.Equals(provider, "Google", StringComparison.OrdinalIgnoreCase) &&
                    (!authSettings.GoogleEnabled || !(providerStatus?.GoogleWebConfigured ?? false)))
                {
                    var msg = settingsLocalizer?["Authentication.Runtime.GoogleDisabled"].Value
                        ?? "Google sign-in is currently unavailable.";
                    throw Taboor_Application.Common.Exceptions.AppException.Forbidden(msg, "GOOGLE_AUTH_DISABLED");
                }

                if (string.Equals(provider, "Facebook", StringComparison.OrdinalIgnoreCase) &&
                    (!authSettings.FacebookEnabled || !(providerStatus?.FacebookWebConfigured ?? false)))
                {
                    var msg = settingsLocalizer?["Authentication.Runtime.FacebookDisabled"].Value
                        ?? "Facebook sign-in is currently unavailable.";
                    throw Taboor_Application.Common.Exceptions.AppException.Forbidden(msg, "FACEBOOK_AUTH_DISABLED");
                }
            }

            var redirectUrl = Url.Action(nameof(ExternalLoginCallback), "Auth", new { returnUrl }, Request.Scheme);
            var properties = _signInManager.ConfigureExternalAuthenticationProperties(provider, redirectUrl!);
            return Challenge(properties, provider);
        }

        /// <summary>
        /// Handles the callback from external authentication providers.
        /// </summary>
        [HttpGet("ExternalLoginCallback")]
        public async Task<IActionResult> ExternalLoginCallback([FromQuery] string? returnUrl = null, [FromQuery] string? remoteError = null, CancellationToken ct = default)
        {
            _logger.LogInformation("External login callback received");

            var result = await _sender.Send(new ExternalLoginCallbackCommand(remoteError, returnUrl), ct);

            if (!string.IsNullOrEmpty(remoteError) || string.IsNullOrEmpty(result.Email) || string.IsNullOrEmpty(result.Token))
            {
                return Redirect($"{returnUrl}?error=external_login_failed");
            }

            var separator = returnUrl!.Contains("?") ? "&" : "?";
            var url = $"{returnUrl}{separator}email={Uri.EscapeDataString(result.Email)}&isNewUser={result.IsNewUser.ToString().ToLower()}";
            if (!string.IsNullOrEmpty(result.Token))
            {
                url += $"&token={Uri.EscapeDataString(result.Token)}";
            }
            if (!string.IsNullOrEmpty(result.RefreshToken))
            {
                url += $"&refreshToken={Uri.EscapeDataString(result.RefreshToken)}";
            }
            return Redirect(url);
        }

        /// <summary>
        /// Confirms and completes external user registration.
        /// </summary>
        [HttpPost("ExternalLoginConfirmation")]
        public async Task<IActionResult> ExternalLoginConfirmation([FromBody] ExternalLoginConfirmationCommand command, CancellationToken ct)
        {
            _logger.LogInformation("External login confirmation for email: {Email}", command.Email);

            var result = await _sender.Send(command, ct);

            return Ok(ApiResponse<object>.SuccessResponse(new
            {
                message = "User registered via external provider",
                token = result.Token,
                refreshToken = result.RefreshToken
            }, "External user confirmed"));
        }

        /// <summary>
        /// Handles Google login from a mobile app by validating the Google ID token.
        /// </summary>
        [HttpPost("GoogleMobile")]
        public async Task<IActionResult> GoogleMobileLogin([FromBody] GoogleMobileLoginCommand command, CancellationToken ct)
        {
            _logger.LogInformation("Google mobile login attempt");

            var result = await _sender.Send(command, ct);

            return Ok(ApiResponse<object>.SuccessResponse(new
            {
                email = result.Email,
                isNewUser = result.IsNewUser,
                hasPassword = result.HasPassword,
                token = result.Token,
                refreshToken = result.RefreshToken
            }, result.Message ?? "Google login successful"));
        }

        /// <summary>
        /// Handles Facebook login from a mobile app by validating the Facebook access token.
        /// </summary>
        [HttpPost("FacebookMobile")]
        public async Task<IActionResult> FacebookMobileLogin([FromBody] FacebookMobileLoginCommand command, CancellationToken ct)
        {
            _logger.LogInformation("Facebook mobile login attempt");

            var result = await _sender.Send(command, ct);

            return Ok(ApiResponse<object>.SuccessResponse(new
            {
                email = result.Email,
                isNewUser = result.IsNewUser,
                hasPassword = result.HasPassword,
                token = result.Token,
                refreshToken = result.RefreshToken
            }, result.Message ?? "Facebook login successful"));
        }

        /// <summary>
        /// Web OAuth callback bridge for Facebook Login on mobile.
        /// Receives the OAuth redirect with the token fragment/query and redirects to the app custom URL scheme.
        /// </summary>
        [HttpGet("facebook-callback")]
        [AllowAnonymous]
        public IActionResult FacebookCallback()
        {
            var html = @"<!DOCTYPE html>
<html lang=""ar"" dir=""rtl"">
<head>
    <meta charset=""utf-8"" />
    <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"" />
    <title>جاري تسجيل الدخول...</title>
    <style>
        body {
            font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, Helvetica, Arial, sans-serif;
            background: #f8fafc;
            color: #1e293b;
            display: flex;
            align-items: center;
            justify-content: center;
            height: 100vh;
            margin: 0;
            padding: 20px;
            box-sizing: border-box;
            text-align: center;
        }
        .card {
            background: white;
            padding: 32px 24px;
            border-radius: 16px;
            box-shadow: 0 4px 20px rgba(0,0,0,0.06);
            max-width: 380px;
            width: 100%;
        }
        .spinner {
            width: 40px;
            height: 40px;
            border: 4px solid #e2e8f0;
            border-top: 4px solid #0284c7;
            border-radius: 50%;
            animation: spin 1s linear infinite;
            margin: 0 auto 20px auto;
        }
        @keyframes spin { 0% { transform: rotate(0deg); } 100% { transform: rotate(360deg); } }
        h2 { font-size: 20px; margin: 0 0 8px 0; }
        p { font-size: 14px; color: #64748b; margin: 0 0 20px 0; }
        .btn {
            display: inline-block;
            background: #0284c7;
            color: white;
            text-decoration: none;
            padding: 10px 20px;
            border-radius: 10px;
            font-size: 14px;
            font-weight: 600;
        }
    </style>
    <script>
        (function() {
            var hash = window.location.hash || '';
            var search = window.location.search || '';
            var target = 'taboor://oauth-callback' + (hash || search);
            window.location.href = target;
            window.addEventListener('DOMContentLoaded', function() {
                var btn = document.getElementById('manual-btn');
                if (btn) btn.href = target;
            });
        })();
    </script>
</head>
<body>
    <div class=""card"">
        <div class=""spinner""></div>
        <h2>جاري العودة لتطبيق طابور</h2>
        <p>يرجى الانتظار، سيتم تحويلك تلقائياً...</p>
        <a id=""manual-btn"" class=""btn"" href=""taboor://oauth-callback"">اضغط هنا إذا لم يتم التحويل</a>
    </div>
</body>
</html>";
            return Content(html, "text/html");
        }

        #endregion
    }
}