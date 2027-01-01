namespace Taboor_Application.ServiceInterfaces
{
    /// <summary>
    /// Service interface for generating email templates.
    /// </summary>
    public interface IEmailTemplateService
    {
        /// <summary>
        /// Generates the email verification (OTP) HTML template.
        /// </summary>
        /// <param name="code">The OTP code.</param>
        /// <param name="language">The preferred language ("ar" or "en").</param>
        /// <returns>HTML content of the verification email.</returns>
        string GenerateVerificationEmail(string code, string language);

        /// <summary>
        /// Generates the password reset (OTP) HTML template.
        /// </summary>
        /// <param name="code">The reset code.</param>
        /// <param name="language">The preferred language ("ar" or "en").</param>
        /// <returns>HTML content of the password reset email.</returns>
        string GeneratePasswordResetEmail(string code, string language);

        /// <summary>
        /// Generates the password changed confirmation HTML template.
        /// </summary>
        /// <param name="language">The preferred language ("ar" or "en").</param>
        /// <returns>HTML content of the confirmation email.</returns>
        string GeneratePasswordResetConfirmationEmail(string language);

        /// <summary>
        /// Generates a welcome email for a newly onboarded tenant owner.
        /// When setupCode is provided (new user), includes instructions, the OTP code, and an optional direct setup link.
        /// </summary>
        string GenerateTenantOwnerWelcomeEmail(string tenantName, string ownerName, string? setupCode, string language, string? setupUrl = null);

        string GenerateUserInvitationEmail(string fullName, string inviteUrl, int expiryHours, string language);

        string GenerateEmailChangeVerificationEmail(string fullName, string verifyUrl, string newEmail, int expiryHours, string language);

        string GenerateEmailChangeNotificationEmail(string fullName, string newEmail, string language);
    }
}