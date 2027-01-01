using Taboor_Application.Features.Settings.General;

namespace Taboor_Application.Features.Settings.Email;

public static class EmailTemplateKeys
{
    public const string EmailVerificationOtp = "auth.email_verification_otp";
    public const string PasswordResetOtp = "auth.password_reset_otp";
    public const string PasswordResetConfirmation = "auth.password_reset_confirmation";
    public const string UserInvitation = "invitations.user_invitation";
    public const string TenantOwnerWelcome = "tenants.owner_welcome";
    public const string EmailChangeVerification = "account.email_change_verification";
    public const string EmailChangeNotification = "account.email_change_notification";
    public const string SupportTicketNotification = "support.ticket_notification";
    public const string SecurityNotificationAlert = "security.notification_alert";
}

/// <summary>
/// Authoritative code-defined registry of supported operational email templates.
/// Administrators may customize registered templates, but cannot create arbitrary executable templates.
/// </summary>
public static class EmailTemplateRegistry
{
    private static readonly IReadOnlyList<EmailVariableDefinition> BrandingVariables =
    [
        new("PlatformName", EmailVariableType.Text, false, false, "Email.Var.PlatformName",
            GeneralSettingsDefaults.PlatformNameEn, GeneralSettingsDefaults.PlatformNameAr),
        new("PlatformLogoUrl", EmailVariableType.BrandingAssetUrl, false, false, "Email.Var.PlatformLogoUrl",
            "https://taboor.app/logo-dark.png", "https://taboor.app/logo-dark.png"),
        new("SupportEmail", EmailVariableType.Email, false, false, "Email.Var.SupportEmail",
            "support@taboor.local", "support@taboor.local"),
        new("OfficialWebsite", EmailVariableType.TrustedUrl, false, false, "Email.Var.OfficialWebsite",
            "https://taboor.app", "https://taboor.app"),
        new("CopyrightText", EmailVariableType.Text, false, false, "Email.Var.CopyrightText",
            GeneralSettingsDefaults.CopyrightTextEn, GeneralSettingsDefaults.CopyrightTextAr)
    ];

    public static IReadOnlyList<EmailTemplateDefinition> All { get; } = BuildTemplates();

    private static readonly Dictionary<string, EmailTemplateDefinition> ByKey =
        All.ToDictionary(t => t.TemplateKey, StringComparer.OrdinalIgnoreCase);

    public static EmailTemplateDefinition? Find(string? templateKey)
    {
        if (string.IsNullOrWhiteSpace(templateKey)) return null;
        return ByKey.TryGetValue(templateKey.Trim(), out var def) ? def : null;
    }

    private static IReadOnlyList<EmailTemplateDefinition> BuildTemplates()
    {
        return
        [
            new(
                TemplateKey: EmailTemplateKeys.EmailVerificationOtp,
                Category: EmailTemplateCategory.AccountAndAuth,
                ContractVersion: 1,
                IsSecurityCritical: true,
                SupportsCustomization: true,
                TitleKey: "Email.Template.EmailVerificationOtp.Title",
                DescriptionKey: "Email.Template.EmailVerificationOtp.Description",
                TriggerOperation: "POST /api/Auth/send-code",
                Variables:
                [
                    new("OtpCode", EmailVariableType.SensitiveText, true, true, "Email.Var.OtpCode", "123456", "123456"),
                    new("ExpiryMinutes", EmailVariableType.Integer, true, false, "Email.Var.ExpiryMinutes", "10", "10"),
                    ..BrandingVariables
                ],
                DefaultSubjectEn: "[{{PlatformName}}] Email verification code",
                DefaultHtmlEn: WrapBrandedCard(
                    dir: "ltr",
                    heading: "Verify your email address",
                    bodyHtml: "<p style='margin:0 0 16px;font-size:15px;line-height:1.6;color:#334155;'>Use the verification code below to confirm your email address on {{PlatformName}}.</p>" +
                              "<div style='margin:24px 0;padding:18px;border-radius:12px;background:#f7f5ec;border:1px solid #d6d3c7;text-align:center;'>" +
                              "<span style='font-size:32px;font-weight:800;letter-spacing:8px;color:#1d5358;font-family:monospace;'>{{OtpCode}}</span></div>" +
                              "<p style='margin:0;font-size:13px;color:#64748b;'>This code expires in <strong>{{ExpiryMinutes}} minutes</strong>. Do not share it with anyone.</p>"),
                DefaultSubjectAr: "[{{PlatformName}}] رمز التحقق من البريد الإلكتروني",
                DefaultHtmlAr: WrapBrandedCard(
                    dir: "rtl",
                    heading: "تأكيد البريد الإلكتروني",
                    bodyHtml: "<p style='margin:0 0 16px;font-size:15px;line-height:1.7;color:#334155;'>استخدم رمز التحقق التالي لتأكيد بريدك الإلكتروني في {{PlatformName}}.</p>" +
                              "<div style='margin:24px 0;padding:18px;border-radius:12px;background:#f7f5ec;border:1px solid #d6d3c7;text-align:center;'>" +
                              "<span style='font-size:32px;font-weight:800;letter-spacing:8px;color:#1d5358;font-family:monospace;'>{{OtpCode}}</span></div>" +
                              "<p style='margin:0;font-size:13px;color:#64748b;'>ينتهي هذا الرمز خلال <strong>{{ExpiryMinutes}} دقيقة</strong>. لا تشاركه مع أي شخص.</p>")),

            new(
                TemplateKey: EmailTemplateKeys.PasswordResetOtp,
                Category: EmailTemplateCategory.AccountAndAuth,
                ContractVersion: 1,
                IsSecurityCritical: true,
                SupportsCustomization: true,
                TitleKey: "Email.Template.PasswordResetOtp.Title",
                DescriptionKey: "Email.Template.PasswordResetOtp.Description",
                TriggerOperation: "POST /api/Auth/forgot-password | POST /api/platform/users/{id}/reset-password",
                Variables:
                [
                    new("OtpCode", EmailVariableType.SensitiveText, true, true, "Email.Var.OtpCode", "123456", "123456"),
                    new("ExpiryMinutes", EmailVariableType.Integer, true, false, "Email.Var.ExpiryMinutes", "10", "10"),
                    ..BrandingVariables
                ],
                DefaultSubjectEn: "[{{PlatformName}}] Password reset verification code",
                DefaultHtmlEn: WrapBrandedCard(
                    dir: "ltr",
                    heading: "Reset your password",
                    bodyHtml: "<p style='margin:0 0 16px;font-size:15px;line-height:1.6;color:#334155;'>Enter the code below to reset your {{PlatformName}} account password.</p>" +
                              "<div style='margin:24px 0;padding:18px;border-radius:12px;background:#f7f5ec;border:1px solid #d6d3c7;text-align:center;'>" +
                              "<span style='font-size:32px;font-weight:800;letter-spacing:8px;color:#1d5358;font-family:monospace;'>{{OtpCode}}</span></div>" +
                              "<p style='margin:0;font-size:13px;color:#64748b;'>This code is valid for <strong>{{ExpiryMinutes}} minutes</strong>. If you did not request a reset, you can safely ignore this email.</p>"),
                DefaultSubjectAr: "[{{PlatformName}}] رمز إعادة تعيين كلمة المرور",
                DefaultHtmlAr: WrapBrandedCard(
                    dir: "rtl",
                    heading: "إعادة تعيين كلمة المرور",
                    bodyHtml: "<p style='margin:0 0 16px;font-size:15px;line-height:1.7;color:#334155;'>أدخل الرمز التالي لإعادة تعيين كلمة مرور حسابك في {{PlatformName}}.</p>" +
                              "<div style='margin:24px 0;padding:18px;border-radius:12px;background:#f7f5ec;border:1px solid #d6d3c7;text-align:center;'>" +
                              "<span style='font-size:32px;font-weight:800;letter-spacing:8px;color:#1d5358;font-family:monospace;'>{{OtpCode}}</span></div>" +
                              "<p style='margin:0;font-size:13px;color:#64748b;'>هذا الرمز صالح لمدة <strong>{{ExpiryMinutes}} دقيقة</strong>. إذا لم تطلب إعادة التعيين يمكنك تجاهل هذه الرسالة.</p>")),

            new(
                TemplateKey: EmailTemplateKeys.PasswordResetConfirmation,
                Category: EmailTemplateCategory.AccountAndAuth,
                ContractVersion: 1,
                IsSecurityCritical: true,
                SupportsCustomization: true,
                TitleKey: "Email.Template.PasswordResetConfirmation.Title",
                DescriptionKey: "Email.Template.PasswordResetConfirmation.Description",
                TriggerOperation: "POST /api/Auth/reset-password",
                Variables: [..BrandingVariables],
                DefaultSubjectEn: "{{PlatformName}} - Password Changed",
                DefaultHtmlEn: WrapBrandedCard(
                    dir: "ltr",
                    heading: "Your password has been changed",
                    bodyHtml: "<p style='margin:0 0 12px;font-size:15px;line-height:1.6;color:#334155;'>Your {{PlatformName}} account password was updated successfully.</p>" +
                              "<p style='margin:0;font-size:13px;color:#64748b;'>All previous active sessions have been signed out for your security. Contact {{SupportEmail}} if you did not make this change.</p>"),
                DefaultSubjectAr: "{{PlatformName}} - تم تغيير كلمة المرور",
                DefaultHtmlAr: WrapBrandedCard(
                    dir: "rtl",
                    heading: "تم تغيير كلمة المرور بنجاح",
                    bodyHtml: "<p style='margin:0 0 12px;font-size:15px;line-height:1.7;color:#334155;'>تم تحديث كلمة مرور حسابك في {{PlatformName}} بنجاح.</p>" +
                              "<p style='margin:0;font-size:13px;color:#64748b;'>تم تسجيل الخروج من جميع الجلسات النشطة السابقة لحماية حسابك. تواصل معنا عبر {{SupportEmail}} إذا لم تقم بهذا التغيير.</p>")),

            new(
                TemplateKey: EmailTemplateKeys.UserInvitation,
                Category: EmailTemplateCategory.InvitationsAndBusiness,
                ContractVersion: 1,
                IsSecurityCritical: true,
                SupportsCustomization: true,
                TitleKey: "Email.Template.UserInvitation.Title",
                DescriptionKey: "Email.Template.UserInvitation.Description",
                TriggerOperation: "CreatePlatformUser | ResendInvitation | AddTenantMember | CreateTenant",
                Variables:
                [
                    new("UserName", EmailVariableType.Text, true, false, "Email.Var.UserName", "Sample User", "مستخدم تجريبي"),
                    new("InvitationUrl", EmailVariableType.SensitiveUrl, true, true, "Email.Var.InvitationUrl",
                        "https://taboor.app/accept-invitation?token=sample-preview", "https://taboor.app/accept-invitation?token=sample-preview"),
                    new("ExpiryHours", EmailVariableType.Integer, true, false, "Email.Var.ExpiryHours", "48", "48"),
                    ..BrandingVariables
                ],
                DefaultSubjectEn: "You're invited to join {{PlatformName}}",
                DefaultHtmlEn: WrapBrandedCard(
                    dir: "ltr",
                    heading: "Welcome to {{PlatformName}}, {{UserName}}",
                    bodyHtml: "<p style='margin:0 0 16px;font-size:15px;line-height:1.6;color:#334155;'>An account has been created for you on {{PlatformName}}. Click the button below to set your password and activate your access.</p>" +
                              "<div style='margin:24px 0;text-align:center;'><a href='{{InvitationUrl}}' style='display:inline-block;padding:12px 28px;border-radius:10px;background:#1d5358;color:#ffffff;font-weight:700;font-size:15px;text-decoration:none;'>Accept Invitation</a></div>" +
                              "<p style='margin:0;font-size:13px;color:#64748b;'>This invitation expires in <strong>{{ExpiryHours}} hours</strong>.</p>"),
                DefaultSubjectAr: "دعوة للانضمام إلى {{PlatformName}}",
                DefaultHtmlAr: WrapBrandedCard(
                    dir: "rtl",
                    heading: "مرحباً بك في {{PlatformName}}، {{UserName}}",
                    bodyHtml: "<p style='margin:0 0 16px;font-size:15px;line-height:1.7;color:#334155;'>تم إنشاء حساب لك على منصة {{PlatformName}}. اضغط على الزر التالي لتعيين كلمة المرور وتفعيل حسابك.</p>" +
                              "<div style='margin:24px 0;text-align:center;'><a href='{{InvitationUrl}}' style='display:inline-block;padding:12px 28px;border-radius:10px;background:#1d5358;color:#ffffff;font-weight:700;font-size:15px;text-decoration:none;'>قبول الدعوة</a></div>" +
                              "<p style='margin:0;font-size:13px;color:#64748b;'>تنتهي صلاحية هذه الدعوة خلال <strong>{{ExpiryHours}} ساعة</strong>.</p>")),

            new(
                TemplateKey: EmailTemplateKeys.TenantOwnerWelcome,
                Category: EmailTemplateCategory.InvitationsAndBusiness,
                ContractVersion: 1,
                IsSecurityCritical: true,
                SupportsCustomization: true,
                TitleKey: "Email.Template.TenantOwnerWelcome.Title",
                DescriptionKey: "Email.Template.TenantOwnerWelcome.Description",
                TriggerOperation: "POST /api/platform/tenants",
                Variables:
                [
                    new("TenantName", EmailVariableType.Text, true, false, "Email.Var.TenantName", "Al Noor Clinic", "عيادة النور"),
                    new("OwnerName", EmailVariableType.Text, true, false, "Email.Var.OwnerName", "Sample Owner", "مالك تجريبي"),
                    new("SetupCode", EmailVariableType.SensitiveText, false, true, "Email.Var.SetupCode", "123456", "123456"),
                    new("SetupUrl", EmailVariableType.SensitiveUrl, false, true, "Email.Var.SetupUrl",
                        "https://taboor.app/set-password", "https://taboor.app/set-password"),
                    ..BrandingVariables
                ],
                DefaultSubjectEn: "Welcome to {{PlatformName}} - Your Business Is Ready",
                DefaultHtmlEn: WrapBrandedCard(
                    dir: "ltr",
                    heading: "Welcome, {{OwnerName}}!",
                    bodyHtml: "<p style='margin:0 0 14px;font-size:15px;line-height:1.6;color:#334155;'>Your business <strong>{{TenantName}}</strong> has been onboarded on {{PlatformName}}.</p>" +
                              "<p style='margin:0 0 12px;font-size:14px;color:#334155;'>Setup code (if required): <strong style='font-family:monospace;color:#1d5358;'>{{SetupCode}}</strong></p>" +
                              "<div style='margin:20px 0;text-align:center;'><a href='{{SetupUrl}}' style='display:inline-block;padding:12px 24px;border-radius:10px;background:#1d5358;color:#ffffff;font-weight:700;text-decoration:none;'>Open Business Portal</a></div>"),
                DefaultSubjectAr: "مرحباً بك في {{PlatformName}} - تم تجهيز منشأتك",
                DefaultHtmlAr: WrapBrandedCard(
                    dir: "rtl",
                    heading: "أهلاً بك، {{OwnerName}}!",
                    bodyHtml: "<p style='margin:0 0 14px;font-size:15px;line-height:1.7;color:#334155;'>تم إنشاء منشأتك <strong>{{TenantName}}</strong> بنجاح على منصة {{PlatformName}}.</p>" +
                              "<p style='margin:0 0 12px;font-size:14px;color:#334155;'>رمز التفعيل (إن وجد): <strong style='font-family:monospace;color:#1d5358;'>{{SetupCode}}</strong></p>" +
                              "<div style='margin:20px 0;text-align:center;'><a href='{{SetupUrl}}' style='display:inline-block;padding:12px 24px;border-radius:10px;background:#1d5358;color:#ffffff;font-weight:700;text-decoration:none;'>فتح بوابة المنشأة</a></div>")),

            new(
                TemplateKey: EmailTemplateKeys.EmailChangeVerification,
                Category: EmailTemplateCategory.AccountAndAuth,
                ContractVersion: 1,
                IsSecurityCritical: true,
                SupportsCustomization: true,
                TitleKey: "Email.Template.EmailChangeVerification.Title",
                DescriptionKey: "Email.Template.EmailChangeVerification.Description",
                TriggerOperation: "POST /api/platform/users/{id}/request-email-change",
                Variables:
                [
                    new("UserName", EmailVariableType.Text, true, false, "Email.Var.UserName", "Sample User", "مستخدم تجريبي"),
                    new("NewEmail", EmailVariableType.Email, true, false, "Email.Var.NewEmail", "new-address@taboor.local", "new-address@taboor.local"),
                    new("VerifyUrl", EmailVariableType.SensitiveUrl, true, true, "Email.Var.VerifyUrl",
                        "https://taboor.app/verify-email-change?token=sample-preview", "https://taboor.app/verify-email-change?token=sample-preview"),
                    new("ExpiryHours", EmailVariableType.Integer, true, false, "Email.Var.ExpiryHours", "24", "24"),
                    ..BrandingVariables
                ],
                DefaultSubjectEn: "Verify your new email address on {{PlatformName}}",
                DefaultHtmlEn: WrapBrandedCard(
                    dir: "ltr",
                    heading: "Confirm your new email address",
                    bodyHtml: "<p style='margin:0 0 16px;font-size:15px;line-height:1.6;color:#334155;'>Hello {{UserName}}, please confirm changing your {{PlatformName}} account email to <strong>{{NewEmail}}</strong>.</p>" +
                              "<div style='margin:24px 0;text-align:center;'><a href='{{VerifyUrl}}' style='display:inline-block;padding:12px 28px;border-radius:10px;background:#1d5358;color:#ffffff;font-weight:700;text-decoration:none;'>Verify New Email</a></div>" +
                              "<p style='margin:0;font-size:13px;color:#64748b;'>This verification link expires in <strong>{{ExpiryHours}} hours</strong>.</p>"),
                DefaultSubjectAr: "تأكيد بريدك الإلكتروني الجديد في {{PlatformName}}",
                DefaultHtmlAr: WrapBrandedCard(
                    dir: "rtl",
                    heading: "تأكيد البريد الإلكتروني الجديد",
                    bodyHtml: "<p style='margin:0 0 16px;font-size:15px;line-height:1.7;color:#334155;'>مرحباً {{UserName}}، يرجى تأكيد تغيير بريد حسابك في {{PlatformName}} إلى <strong>{{NewEmail}}</strong>.</p>" +
                              "<div style='margin:24px 0;text-align:center;'><a href='{{VerifyUrl}}' style='display:inline-block;padding:12px 28px;border-radius:10px;background:#1d5358;color:#ffffff;font-weight:700;text-decoration:none;'>تأكيد البريد الجديد</a></div>" +
                              "<p style='margin:0;font-size:13px;color:#64748b;'>ينتهي رابط التحقق خلال <strong>{{ExpiryHours}} ساعة</strong>.</p>")),

            new(
                TemplateKey: EmailTemplateKeys.EmailChangeNotification,
                Category: EmailTemplateCategory.AccountAndAuth,
                ContractVersion: 1,
                IsSecurityCritical: true,
                SupportsCustomization: true,
                TitleKey: "Email.Template.EmailChangeNotification.Title",
                DescriptionKey: "Email.Template.EmailChangeNotification.Description",
                TriggerOperation: "POST /api/platform/users/{id}/request-email-change",
                Variables:
                [
                    new("UserName", EmailVariableType.Text, true, false, "Email.Var.UserName", "Sample User", "مستخدم تجريبي"),
                    new("NewEmail", EmailVariableType.Email, true, false, "Email.Var.NewEmail", "new-address@taboor.local", "new-address@taboor.local"),
                    ..BrandingVariables
                ],
                DefaultSubjectEn: "Security notice: Email change requested on {{PlatformName}}",
                DefaultHtmlEn: WrapBrandedCard(
                    dir: "ltr",
                    heading: "Email change requested",
                    bodyHtml: "<p style='margin:0 0 12px;font-size:15px;line-height:1.6;color:#334155;'>Hello {{UserName}}, a request was made to change your {{PlatformName}} email address to <strong>{{NewEmail}}</strong>.</p>" +
                              "<p style='margin:0;font-size:13px;color:#64748b;'>If you did not initiate this request, contact {{SupportEmail}} immediately.</p>"),
                DefaultSubjectAr: "تنبيه أمني: طلب تغيير البريد الإلكتروني في {{PlatformName}}",
                DefaultHtmlAr: WrapBrandedCard(
                    dir: "rtl",
                    heading: "طلب تغيير البريد الإلكتروني",
                    bodyHtml: "<p style='margin:0 0 12px;font-size:15px;line-height:1.7;color:#334155;'>مرحباً {{UserName}}، تم تقديم طلب لتغيير بريد حسابك في {{PlatformName}} إلى <strong>{{NewEmail}}</strong>.</p>" +
                              "<p style='margin:0;font-size:13px;color:#64748b;'>إذا لم تقم بهذا الطلب، يرجى التواصل فوراً عبر {{SupportEmail}}.</p>")),

            new(
                TemplateKey: EmailTemplateKeys.SupportTicketNotification,
                Category: EmailTemplateCategory.Support,
                ContractVersion: 1,
                IsSecurityCritical: false,
                SupportsCustomization: true,
                TitleKey: "Email.Template.SupportTicketNotification.Title",
                DescriptionKey: "Email.Template.SupportTicketNotification.Description",
                TriggerOperation: "NotificationService (Support ticket lifecycle & reply notifications)",
                Variables:
                [
                    new("Title", EmailVariableType.Text, true, false, "Email.Var.NotificationTitle", "Ticket #SUP-1042 Updated", "تحديث التذكرة #SUP-1042"),
                    new("Message", EmailVariableType.Text, true, false, "Email.Var.NotificationMessage",
                        "An agent replied to your support ticket.", "قام فريق الدعم بالرد على تذكرتك."),
                    new("ActionUrl", EmailVariableType.TrustedUrl, false, false, "Email.Var.ActionUrl",
                        "https://taboor.app/support", "https://taboor.app/support"),
                    ..BrandingVariables
                ],
                DefaultSubjectEn: "[{{PlatformName}}] {{Title}}",
                DefaultHtmlEn: WrapBrandedCard(
                    dir: "ltr",
                    heading: "{{Title}}",
                    bodyHtml: "<p style='margin:0 0 16px;font-size:15px;line-height:1.6;color:#334155;'>{{Message}}</p>" +
                              "<p style='margin:0;font-size:13px;color:#64748b;'>You can review updates inside {{PlatformName}}.</p>"),
                DefaultSubjectAr: "[{{PlatformName}}] {{Title}}",
                DefaultHtmlAr: WrapBrandedCard(
                    dir: "rtl",
                    heading: "{{Title}}",
                    bodyHtml: "<p style='margin:0 0 16px;font-size:15px;line-height:1.7;color:#334155;'>{{Message}}</p>" +
                              "<p style='margin:0;font-size:13px;color:#64748b;'>يمكنك متابعة التحديثات عبر منصة {{PlatformName}}.</p>")),

            new(
                TemplateKey: EmailTemplateKeys.SecurityNotificationAlert,
                Category: EmailTemplateCategory.Security,
                ContractVersion: 1,
                IsSecurityCritical: true,
                SupportsCustomization: true,
                TitleKey: "Email.Template.SecurityNotificationAlert.Title",
                DescriptionKey: "Email.Template.SecurityNotificationAlert.Description",
                TriggerOperation: "NotificationService (Security.NewSession, PasswordChanged, AccountLockout, SessionRevoked)",
                Variables:
                [
                    new("Title", EmailVariableType.Text, true, false, "Email.Var.NotificationTitle", "New Sign-In Session Detected", "تم رصد جلسة تسجيل دخول جديدة"),
                    new("Message", EmailVariableType.Text, true, false, "Email.Var.NotificationMessage",
                        "A new sign-in session was started for your account.", "تم بدء جلسة تسجيل دخول جديدة لحسابك."),
                    new("ActionUrl", EmailVariableType.TrustedUrl, false, false, "Email.Var.ActionUrl",
                        "https://taboor.app/platform-settings?section=security", "https://taboor.app/platform-settings?section=security"),
                    ..BrandingVariables
                ],
                DefaultSubjectEn: "[{{PlatformName}}] Security Alert: {{Title}}",
                DefaultHtmlEn: WrapBrandedCard(
                    dir: "ltr",
                    heading: "{{Title}}",
                    bodyHtml: "<p style='margin:0 0 16px;font-size:15px;line-height:1.6;color:#334155;'>{{Message}}</p>" +
                              "<p style='margin:0;font-size:13px;color:#64748b;'>If you do not recognize this activity, contact {{SupportEmail}} immediately.</p>"),
                DefaultSubjectAr: "[{{PlatformName}}] تنبيه أمني: {{Title}}",
                DefaultHtmlAr: WrapBrandedCard(
                    dir: "rtl",
                    heading: "{{Title}}",
                    bodyHtml: "<p style='margin:0 0 16px;font-size:15px;line-height:1.7;color:#334155;'>{{Message}}</p>" +
                              "<p style='margin:0;font-size:13px;color:#64748b;'>إذا لم تتعرف على هذا النشاط، يرجى التواصل فوراً عبر {{SupportEmail}}.</p>"))
        ];
    }

    private static string WrapBrandedCard(string dir, string heading, string bodyHtml)
    {
        var align = dir == "rtl" ? "right" : "left";
        return $@"<!DOCTYPE html>
<html lang=""{(dir == "rtl" ? "ar" : "en")}"" dir=""{dir}"">
<body style=""margin:0;padding:0;background-color:#f7f5ec;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Arial,sans-serif;"">
  <table role=""presentation"" width=""100%"" cellpadding=""0"" cellspacing=""0"" style=""background-color:#f7f5ec;padding:24px 12px;"">
    <tr>
      <td align=""center"">
        <table role=""presentation"" width=""600"" cellpadding=""0"" cellspacing=""0"" style=""max-width:600px;width:100%;background:#ffffff;border:1px solid #e5e2d7;border-radius:16px;overflow:hidden;"">
          <tr>
            <td style=""padding:24px 28px;border-bottom:1px solid #efede3;text-align:{align};"">
              <img src=""{{{{PlatformLogoUrl}}}}"" alt=""{{{{PlatformName}}}}"" style=""height:36px;width:auto;max-width:140px;vertical-align:middle;"" />
            </td>
          </tr>
          <tr>
            <td style=""padding:28px;text-align:{align};"">
              <h1 style=""margin:0 0 16px;font-size:20px;line-height:1.4;color:#1d5358;font-weight:700;"">{heading}</h1>
              {bodyHtml}
            </td>
          </tr>
          <tr>
            <td style=""padding:18px 28px;background:#faf9f4;border-top:1px solid #efede3;font-size:12px;color:#64748b;text-align:{align};"">
              <div>{{{{CopyrightText}}}}</div>
              <div style=""margin-top:4px;"">{{{{SupportEmail}}}}</div>
            </td>
          </tr>
        </table>
      </td>
    </tr>
  </table>
</body>
</html>";
    }
}
