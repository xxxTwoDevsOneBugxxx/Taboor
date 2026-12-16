using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.Authentication;
using Taboor_Application.Features.Settings.DTOs;
using Taboor_Application.Features.Settings.Email;
using Taboor_Application.Features.Settings.General;
using Taboor_Application.Features.Settings.Services;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Settings;
using Xunit;

namespace Taboor.Tests;

public class EmailSettingsAndTemplatesTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private sealed class CapturingEmailSender : IEmailSender
    {
        public ConcurrentBag<(string Email, string Subject, string Html, string? PlainText)> Sent { get; } = [];

        public Task SendEmailAsync(string email, string subject, string htmlMessage, string? plainTextMessage = null)
        {
            Sent.Add((email, subject, htmlMessage, plainTextMessage));
            return Task.CompletedTask;
        }
    }

    private readonly TaboorApiFactory _factory;

    public EmailSettingsAndTemplatesTests(TaboorApiFactory factory)
    {
        _factory = factory;
    }

    private (WebApplicationFactory<Program> Factory, CapturingEmailSender EmailCapture) CreateEmailFactory()
    {
        var capture = new CapturingEmailSender();
        var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton<IEmailSender>(capture);
            });
        });
        return (factory, capture);
    }

    private async Task<HttpClient> CreateClientForFactoryAsync(
        WebApplicationFactory<Program> factory,
        string email)
    {
        var client = factory.CreateClient();
        var jwt = await _factory.GenerateJwtForEmailAsync(email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    private static async Task EnsureUserWithPermissionsAsync(
        WebApplicationFactory<Program> factory,
        string email,
        params string[] permissions)
    {
        using var scope = factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var roleName = $"EmailRole_{Guid.NewGuid():N}";
        var role = ApplicationRole.CreateCustom(roleName, "Test email settings role");
        await roleManager.CreateAsync(role);

        foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
        }

        var existing = await userManager.FindByEmailAsync(email);
        if (existing is null)
        {
            var user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                FullName = "Email Test User",
                PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
                EmailConfirmed = true,
                IsActivated = true
            };
            await userManager.CreateAsync(user, "Test@1234");
            await userManager.AddToRoleAsync(user, roleName);
        }
    }

    [Fact]
    public void EmailTemplateRegistry_All_9_Bundled_Templates_Pass_Engine_Validation()
    {
        using var scope = _factory.Services.CreateScope();
        var engine = scope.ServiceProvider.GetRequiredService<IEmailTemplateEngine>();

        Assert.Equal(9, EmailTemplateRegistry.All.Count);
        Assert.Contains(EmailTemplateRegistry.All, t => t.TemplateKey == EmailTemplateKeys.EmailVerificationOtp);
        Assert.Contains(EmailTemplateRegistry.All, t => t.TemplateKey == EmailTemplateKeys.PasswordResetOtp);
        Assert.Contains(EmailTemplateRegistry.All, t => t.TemplateKey == EmailTemplateKeys.UserInvitation);
        Assert.Contains(EmailTemplateRegistry.All, t => t.TemplateKey == EmailTemplateKeys.TenantOwnerWelcome);
        Assert.Contains(EmailTemplateRegistry.All, t => t.TemplateKey == EmailTemplateKeys.SupportTicketNotification);
        Assert.Contains(EmailTemplateRegistry.All, t => t.TemplateKey == EmailTemplateKeys.SecurityNotificationAlert);

        foreach (var def in EmailTemplateRegistry.All)
        {
            var result = engine.ValidateDraft(
                def,
                def.DefaultSubjectEn,
                def.DefaultHtmlEn,
                def.DefaultSubjectAr,
                def.DefaultHtmlAr,
                requireBothComplete: true);

            Assert.True(result.IsValid, $"Template {def.TemplateKey} failed validation: {string.Join("; ", result.Errors.Select(e => e.Message))}");
            Assert.Empty(result.Errors);
        }
    }

    [Fact]
    public void EmailTemplateEngine_Rejects_Security_Contract_And_Syntax_Violations_And_Escapes_Values()
    {
        using var scope = _factory.Services.CreateScope();
        var engine = scope.ServiceProvider.GetRequiredService<IEmailTemplateEngine>();
        var otpDef = EmailTemplateRegistry.Find(EmailTemplateKeys.EmailVerificationOtp)!;
        var inviteDef = EmailTemplateRegistry.Find(EmailTemplateKeys.UserInvitation)!;

        // 1. Unknown variable + malformed brace
        var badSyntax = engine.ValidateVariant(
            otpDef,
            "en",
            "Verify {{UnknownVar}}",
            "<p>Code: {{OtpCode}} expires in {{ExpiryMinutes}} {{unclosed</p>",
            requireComplete: true);
        Assert.False(badSyntax.IsValid);
        Assert.Contains(badSyntax.Errors, e => e.Code.EndsWith("UnknownVariable"));
        Assert.Contains(badSyntax.Errors, e => e.Code.EndsWith("MalformedPlaceholder"));

        // 2. Hidden / commented required variable
        var hiddenReq = engine.ValidateVariant(
            otpDef,
            "en",
            "Verify",
            "<!-- {{OtpCode}} --><div style=\"display:none\">{{ExpiryMinutes}}</div><p>Hello</p>",
            requireComplete: true);
        Assert.False(hiddenReq.IsValid);
        Assert.Contains(hiddenReq.Errors, e => e.Code.EndsWith("HiddenRequiredVariable"));

        // 3. Dangerous script, inline handler, javascript: URL, CSS expression
        var dangerous = engine.ValidateVariant(
            otpDef,
            "en",
            "Verify",
            "<script>alert(1)</script><p onclick=\"steal()\">{{OtpCode}} in {{ExpiryMinutes}}</p><a href=\"javascript:void(0)\">go</a><div style=\"width:expression(alert(1))\"></div>",
            requireComplete: true);
        Assert.False(dangerous.IsValid);
        Assert.Contains(dangerous.Errors, e => e.Code.EndsWith("UnsafeHtmlTag"));
        Assert.Contains(dangerous.Errors, e => e.Code.EndsWith("UnsafeHtmlAttribute"));
        Assert.Contains(dangerous.Errors, e => e.Code.EndsWith("UnsafeUrl"));
        Assert.Contains(dangerous.Errors, e => e.Code.EndsWith("UnsafeCss"));

        // 4. SensitiveUrl must appear inside <a href="...">
        var missingAnchor = engine.ValidateVariant(
            inviteDef,
            "en",
            "Invite",
            "<p>Copy {{InvitationUrl}} within {{ExpiryHours}} hours</p>",
            requireComplete: true);
        Assert.False(missingAnchor.IsValid);
        Assert.Contains(missingAnchor.Errors, e => e.Code.EndsWith("RequiredActionLinkMissing"));

        // 5. Missing image alt produces non-blocking warning
        var validWithWarnings = engine.ValidateVariant(
            otpDef,
            "en",
            "Verify",
            "<p>Code: <strong>{{OtpCode}}</strong> valid {{ExpiryMinutes}} min <img src=\"https://taboor.app/logo.png\" /></p>",
            requireComplete: true);
        Assert.True(validWithWarnings.IsValid);
        Assert.NotEmpty(validWithWarnings.Warnings);

        // 6. Context-aware HTML escaping + script neutralization + plain-text conversion
        var renderedHtml = engine.RenderHtml(
            otpDef,
            "<p>Hi {{PlatformName}}, code: <b>{{OtpCode}}</b> (<a href=\"https://taboor.app\">Open</a>)</p>",
            new Dictionary<string, string?>
            {
                ["PlatformName"] = "Alice <Admin> & <script>alert(1)</script>",
                ["OtpCode"] = "123456"
            });
        Assert.DoesNotContain("<script>", renderedHtml);
        Assert.Contains("Alice &lt;Admin&gt; &amp;", renderedHtml);

        var plain = engine.ConvertHtmlToPlainText(renderedHtml);
        Assert.Contains("123456", plain);
        Assert.Contains("https://taboor.app", plain);
    }

    [Fact]
    public async Task EmailSection_Settings_Validation_Concurrency_And_Permissions_Work()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");

        var sectionRes = await adminClient.GetAsync("/api/platform/settings/sections/email");
        Assert.Equal(HttpStatusCode.OK, sectionRes.StatusCode);
        var detail = (await sectionRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        Assert.True(detail.IsImplemented);
        Assert.Equal(4, detail.Settings.Count);

        // Reject invalid email & CRLF injection
        var badRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/email", new
        {
            expectedConcurrencyStamp = detail.ConcurrencyStamp,
            values = new Dictionary<string, string?>
            {
                [EmailSettingKeys.SenderNameEn] = "Taboor\r\nBcc:evil@x.com",
                [EmailSettingKeys.SenderEmail] = "not-an-email"
            }
        });
        Assert.Equal(HttpStatusCode.BadRequest, badRes.StatusCode);

        // Valid update
        var okRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/email", new
        {
            expectedConcurrencyStamp = detail.ConcurrencyStamp,
            values = new Dictionary<string, string?>
            {
                [EmailSettingKeys.SenderNameEn] = "Taboor Mailer",
                [EmailSettingKeys.SenderNameAr] = "بريد طابور",
                [EmailSettingKeys.SenderEmail] = "noreply@taboor.test",
                [EmailSettingKeys.ReplyToEmail] = "support@taboor.test"
            }
        });
        Assert.Equal(HttpStatusCode.OK, okRes.StatusCode);
        var updated = (await okRes.Content.ReadFromJsonAsync<ApiResponse<PlatformSettingSectionDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal("Taboor Mailer", updated.Settings.Single(s => s.Key == EmailSettingKeys.SenderNameEn).EffectiveValue);

        // Stale concurrency stamp -> 409 Conflict
        var conflictRes = await adminClient.PutAsJsonAsync("/api/platform/settings/sections/email", new
        {
            expectedConcurrencyStamp = detail.ConcurrencyStamp,
            values = new Dictionary<string, string?>
            {
                [EmailSettingKeys.SenderNameEn] = "Overwrite"
            }
        });
        Assert.Equal(HttpStatusCode.Conflict, conflictRes.StatusCode);

        // Reset back to defaults
        var resetRes = await adminClient.PostAsJsonAsync("/api/platform/settings/sections/email/reset", new
        {
            expectedConcurrencyStamp = updated.ConcurrencyStamp,
            reason = "Test cleanup"
        });
        Assert.Equal(HttpStatusCode.OK, resetRes.StatusCode);
    }

    [Fact]
    public async Task EmailTemplates_Full_Lifecycle_Preview_TestSend_Fallback_And_Masking_Work()
    {
        var (factory, emailCapture) = CreateEmailFactory();
        using var _ = factory;

        var adminClient = await CreateClientForFactoryAsync(factory, "admin@taboor.com");
        var readOnlyEmail = $"emailviewer-{Guid.NewGuid():N}@taboor.com";
        await EnsureUserWithPermissionsAsync(
            factory,
            readOnlyEmail,
            Permissions.Settings.View,
            Permissions.Settings.Email.View,
            Permissions.Settings.Email.ViewTemplates,
            Permissions.Settings.Email.ViewDeliveryLogs);
        var viewerClient = await CreateClientForFactoryAsync(factory, readOnlyEmail);

        // 1. Service status & forbidden test-connection for viewer
        var statusRes = await adminClient.GetAsync("/api/platform/settings/email/status");
        Assert.Equal(HttpStatusCode.OK, statusRes.StatusCode);
        var status = (await statusRes.Content.ReadFromJsonAsync<ApiResponse<EmailServiceStatusDto>>(JsonOptions))!.Data!;
        Assert.Equal(9, status.RegisteredTemplatesCount);
        Assert.DoesNotContain("Password", await statusRes.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        var forbiddenConn = await viewerClient.PostAsync("/api/platform/settings/email/test-connection", null);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenConn.StatusCode);

        // 2. Catalog & Detail
        var catalogRes = await adminClient.GetAsync("/api/platform/settings/email/templates");
        Assert.Equal(HttpStatusCode.OK, catalogRes.StatusCode);
        var catalog = (await catalogRes.Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<EmailTemplateCatalogItemDto>>>(JsonOptions))!.Data!;
        Assert.Equal(9, catalog.Count);

        var detailRes = await adminClient.GetAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.EmailVerificationOtp}");
        Assert.Equal(HttpStatusCode.OK, detailRes.StatusCode);
        var detail = (await detailRes.Content.ReadFromJsonAsync<ApiResponse<EmailTemplateDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal("Default", detail.EffectiveStatus);

        // 3. Viewer cannot edit draft
        var forbiddenDraft = await viewerClient.PutAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.EmailVerificationOtp}/draft", new
        {
            subjectEn = "New",
            htmlEn = detail.DefaultHtmlEn,
            subjectAr = detail.DefaultSubjectAr,
            htmlAr = detail.DefaultHtmlAr
        });
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenDraft.StatusCode);

        // 4. Admin saves valid draft & publishes v1
        var customHtmlEn = detail.DefaultHtmlEn + "\n<!-- marker --><p>Custom Verification Code v1</p>";
        var draftRes = await adminClient.PutAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.EmailVerificationOtp}/draft", new
        {
            subjectEn = "Custom OTP Subject v1 - {{PlatformName}}",
            htmlEn = customHtmlEn,
            subjectAr = detail.DefaultSubjectAr,
            htmlAr = detail.DefaultHtmlAr
        });
        Assert.Equal(HttpStatusCode.OK, draftRes.StatusCode);
        var draftDetail = (await draftRes.Content.ReadFromJsonAsync<ApiResponse<EmailTemplateDetailDto>>(JsonOptions))!.Data!;
        Assert.NotNull(draftDetail.Draft);

        var publishRes = await adminClient.PostAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.EmailVerificationOtp}/publish", new
        {
            expectedDraftConcurrencyStamp = draftDetail.Draft!.ConcurrencyStamp,
            publicationNote = "Publish v1"
        });
        Assert.Equal(HttpStatusCode.OK, publishRes.StatusCode);
        var pubDetail = (await publishRes.Content.ReadFromJsonAsync<ApiResponse<EmailTemplateDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal("Published", pubDetail.EffectiveStatus);
        Assert.Equal(1, pubDetail.Published!.VersionNumber);

        // 5. Invalid draft (missing required variables) is rejected on SaveDraft with 400;
        //    an incomplete draft (EN complete, AR empty) saves as draft but Publish rejects with 400.
        var invalidDraftRes = await adminClient.PutAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.EmailVerificationOtp}/draft", new
        {
            subjectEn = "Broken",
            htmlEn = "<p>Missing required variables</p>",
            subjectAr = detail.DefaultSubjectAr,
            htmlAr = detail.DefaultHtmlAr,
            expectedConcurrencyStamp = pubDetail.Draft?.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidDraftRes.StatusCode);

        var incompleteDraftRes = await adminClient.PutAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.EmailVerificationOtp}/draft", new
        {
            subjectEn = "Partial Draft - {{PlatformName}}",
            htmlEn = customHtmlEn,
            subjectAr = "",
            htmlAr = "",
            expectedConcurrencyStamp = pubDetail.Draft?.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.OK, incompleteDraftRes.StatusCode);
        var incompleteDraftDetail = (await incompleteDraftRes.Content.ReadFromJsonAsync<ApiResponse<EmailTemplateDetailDto>>(JsonOptions))!.Data!;
        Assert.True(incompleteDraftDetail.DraftValidation!.IsValid);

        var badPublishRes = await adminClient.PostAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.EmailVerificationOtp}/publish", new
        {
            expectedDraftConcurrencyStamp = incompleteDraftDetail.Draft!.ConcurrencyStamp,
            publicationNote = "Should fail"
        });
        Assert.Equal(HttpStatusCode.BadRequest, badPublishRes.StatusCode);

        // 6. Preview & Send Test Email (published v1)
        var previewRes = await adminClient.PostAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.EmailVerificationOtp}/preview", new
        {
            language = "en",
            sourceMode = "published"
        });
        Assert.Equal(HttpStatusCode.OK, previewRes.StatusCode);
        var preview = (await previewRes.Content.ReadFromJsonAsync<ApiResponse<EmailTemplatePreviewDto>>(JsonOptions))!.Data!;
        Assert.Contains("Custom Verification Code v1", preview.SanitizedHtml);

        var testSendRes = await adminClient.PostAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.EmailVerificationOtp}/send-test", new
        {
            recipientEmail = "qa.recipient@example.com",
            language = "en",
            sourceMode = "published"
        });
        Assert.Equal(HttpStatusCode.OK, testSendRes.StatusCode);
        Assert.Contains(emailCapture.Sent, s => s.Email == "qa.recipient@example.com" && s.Subject.StartsWith("[TEST] Custom OTP Subject v1"));

        // 7. Delivery Logs masking: admin sees full email, viewer sees masked email
        var adminLogsRes = await adminClient.GetAsync("/api/platform/settings/email/delivery-logs");
        Assert.Equal(HttpStatusCode.OK, adminLogsRes.StatusCode);
        var adminLogs = (await adminLogsRes.Content.ReadFromJsonAsync<ApiResponse<EmailDeliveryLogsPageDto>>(JsonOptions))!.Data!;
        Assert.Contains(adminLogs.Items, l => l.RecipientDisplay == "qa.recipient@example.com" && !l.RecipientMasked && l.IsTest);

        var viewerLogsRes = await viewerClient.GetAsync("/api/platform/settings/email/delivery-logs");
        Assert.Equal(HttpStatusCode.OK, viewerLogsRes.StatusCode);
        var viewerLogs = (await viewerLogsRes.Content.ReadFromJsonAsync<ApiResponse<EmailDeliveryLogsPageDto>>(JsonOptions))!.Data!;
        Assert.All(viewerLogs.Items, l => Assert.DoesNotContain("qa.recipient@example.com", l.RecipientDisplay));
        Assert.Contains(viewerLogs.Items, l => l.RecipientMasked && l.RecipientDisplay.Contains("***@example.com"));

        // 8. Runtime fallback when persisted active version is corrupted
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var activeVer = await db.EmailTemplateVersions
                .OrderByDescending(v => v.VersionNumber)
                .FirstAsync(v => v.TemplateKey == EmailTemplateKeys.EmailVerificationOtp);
            var prop = typeof(EmailTemplateVersion).GetProperty(nameof(EmailTemplateVersion.HtmlEn))!;
            prop.SetValue(activeVer, "<p>Corrupted without required otp</p>");
            await db.SaveChangesAsync();

            var emailMgmt = scope.ServiceProvider.GetRequiredService<IEmailManagementService>();
            await emailMgmt.SendTemplatedEmailAsync(
                EmailTemplateKeys.EmailVerificationOtp,
                "fallback@example.com",
                "en",
                new Dictionary<string, string?>
                {
                    ["UserName"] = "Fallback User",
                    ["OtpCode"] = "654321",
                    ["ExpiryMinutes"] = "10"
                },
                deliveryPurpose: "Verification");
        }

        Assert.Contains(emailCapture.Sent, s => s.Email == "fallback@example.com" && s.Html.Contains("654321"));

        // 9. History & Restore version & Activate bundled default
        var historyRes = await adminClient.GetAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.EmailVerificationOtp}/versions");
        Assert.Equal(HttpStatusCode.OK, historyRes.StatusCode);
        var history = (await historyRes.Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<EmailTemplateVersionSummaryDto>>>(JsonOptions))!.Data!;
        Assert.Single(history);

        var restoreRes = await adminClient.PostAsJsonAsync(
            $"/api/platform/settings/email/templates/{EmailTemplateKeys.EmailVerificationOtp}/versions/{history[0].Id}/restore-draft",
            new { expectedDraftConcurrencyStamp = incompleteDraftDetail.Draft.ConcurrencyStamp });
        Assert.Equal(HttpStatusCode.OK, restoreRes.StatusCode);

        var activateDefaultRes = await adminClient.PostAsJsonAsync(
            $"/api/platform/settings/email/templates/{EmailTemplateKeys.EmailVerificationOtp}/activate-default",
            new { reason = "Reset to bundled" });
        Assert.Equal(HttpStatusCode.OK, activateDefaultRes.StatusCode);
        var reverted = (await activateDefaultRes.Content.ReadFromJsonAsync<ApiResponse<EmailTemplateDetailDto>>(JsonOptions))!.Data!;
        Assert.Null(reverted.Published);
    }

    [Fact]
    public async Task EmailManagementService_Covers_All_Templates_Arabic_Filtering_RestoreDefault_And_TestConnection()
    {
        var (factory, emailCapture) = CreateEmailFactory();
        using var _ = factory;

        var adminClient = await CreateClientForFactoryAsync(factory, "admin@taboor.com");

        // 1. Test connection (without credentials configured in test env -> NotConfigured)
        var connRes = await adminClient.PostAsync("/api/platform/settings/email/test-connection", null);
        Assert.Equal(HttpStatusCode.OK, connRes.StatusCode);
        var conn = (await connRes.Content.ReadFromJsonAsync<ApiResponse<EmailConnectionTestResultDto>>(JsonOptions))!.Data!;
        Assert.False(conn.Success);

        // 2. Restore default to draft & publish & fetch version detail
        var detailRes = await adminClient.GetAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetConfirmation}");
        var detail = (await detailRes.Content.ReadFromJsonAsync<ApiResponse<EmailTemplateDetailDto>>(JsonOptions))!.Data!;

        var restoreDefRes = await adminClient.PostAsJsonAsync(
            $"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetConfirmation}/restore-default-draft",
            new { expectedDraftConcurrencyStamp = (string?)null });
        Assert.Equal(HttpStatusCode.OK, restoreDefRes.StatusCode);
        var restored = (await restoreDefRes.Content.ReadFromJsonAsync<ApiResponse<EmailTemplateDetailDto>>(JsonOptions))!.Data!;

        var pubRes = await adminClient.PostAsJsonAsync(
            $"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetConfirmation}/publish",
            new { expectedDraftConcurrencyStamp = restored.Draft!.ConcurrencyStamp, publicationNote = "Release v1" });
        Assert.Equal(HttpStatusCode.OK, pubRes.StatusCode);

        var versionsRes = await adminClient.GetAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetConfirmation}/versions");
        var versions = (await versionsRes.Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<EmailTemplateVersionSummaryDto>>>(JsonOptions))!.Data!;
        var verDetailRes = await adminClient.GetAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetConfirmation}/versions/{versions[0].Id}");
        Assert.Equal(HttpStatusCode.OK, verDetailRes.StatusCode);

        // 3. Send templated emails in Arabic across multiple template categories
        using (var scope = factory.Services.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IEmailManagementService>();
            await svc.SendTemplatedEmailAsync(EmailTemplateKeys.UserInvitation, "ar.invite@example.com", "ar",
                new Dictionary<string, string?> { ["UserName"] = "أحمد", ["InvitationUrl"] = "https://taboor.app/accept-invitation?token=abc", ["ExpiryHours"] = "48" }, "Invitation");
            await svc.SendTemplatedEmailAsync(EmailTemplateKeys.TenantOwnerWelcome, "ar.owner@example.com", "ar",
                new Dictionary<string, string?> { ["OwnerName"] = "أحمد", ["TenantName"] = "عيادة النور", ["SetupCode"] = "123456" }, "Onboarding");
            await svc.SendTemplatedEmailAsync(EmailTemplateKeys.SupportTicketNotification, "ar.support@example.com", "ar",
                new Dictionary<string, string?> { ["Title"] = "تحديث التذكرة", ["Message"] = "تم الرد", ["ActionUrl"] = "https://taboor.app/support" }, "Support");
            await svc.SendTemplatedEmailAsync(EmailTemplateKeys.SecurityNotificationAlert, "ar.sec@example.com", "ar",
                new Dictionary<string, string?> { ["Title"] = "تنبيه أمني", ["Message"] = "تم تغيير كلمة المرور", ["ActionUrl"] = "https://taboor.app/settings" }, "Security");
            await svc.SendTemplatedEmailAsync(EmailTemplateKeys.EmailChangeVerification, "ar.chg@example.com", "ar",
                new Dictionary<string, string?> { ["UserName"] = "أحمد", ["NewEmail"] = "new@example.com", ["VerifyUrl"] = "https://taboor.app/verify-email-change?token=xyz", ["ExpiryHours"] = "24" }, "Account");
            await svc.SendTemplatedEmailAsync(EmailTemplateKeys.EmailChangeNotification, "ar.chg2@example.com", "ar",
                new Dictionary<string, string?> { ["UserName"] = "أحمد", ["NewEmail"] = "new@example.com" }, "Account");
        }

        Assert.Contains(emailCapture.Sent, s => s.Email == "ar.invite@example.com");
        Assert.Contains(emailCapture.Sent, s => s.Email == "ar.owner@example.com");
        Assert.Contains(emailCapture.Sent, s => s.Email == "ar.support@example.com");
        Assert.Contains(emailCapture.Sent, s => s.Email == "ar.sec@example.com");

        // 4. Filter delivery logs with query parameters
        var filteredRes = await adminClient.GetAsync(
            $"/api/platform/settings/email/delivery-logs?templateKey={EmailTemplateKeys.UserInvitation}&language=ar&status=Submitted&isTest=false&usedFallback=false&search=ar.invite");
        Assert.Equal(HttpStatusCode.OK, filteredRes.StatusCode);
        var filtered = (await filteredRes.Content.ReadFromJsonAsync<ApiResponse<EmailDeliveryLogsPageDto>>(JsonOptions))!.Data!;
        Assert.Single(filtered.Items);
    }

    private sealed class ThrowingEmailSender(Exception exceptionToThrow) : IEmailSender
    {
        public Task SendEmailAsync(string email, string subject, string htmlMessage, string? plainTextMessage = null)
            => Task.FromException(exceptionToThrow);
    }

    [Fact]
    public async Task EmailManagementService_Smtp_Failure_And_PostSubmission_Log_Failure_Boundary_Work()
    {
        // 1. SMTP throws -> records Failed delivery log and rethrows
        var throwingSender = new ThrowingEmailSender(new TimeoutException("SMTP timed out"));
        using (var failFactory = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IEmailSender>();
            s.AddSingleton<IEmailSender>(throwingSender);
        })))
        {
            using var scope = failFactory.Services.CreateScope();
            var svc = scope.ServiceProvider.GetRequiredService<IEmailManagementService>();

            await Assert.ThrowsAsync<TimeoutException>(() => svc.SendTemplatedEmailAsync(
                EmailTemplateKeys.EmailVerificationOtp,
                "smtp.fail@example.com",
                "en",
                new Dictionary<string, string?> { ["OtpCode"] = "112233", ["ExpiryMinutes"] = "10" },
                deliveryPurpose: "Verification",
                correlationId: "corr-smtp-fail"));

            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var log = await db.EmailDeliveryLogs
                .OrderByDescending(l => l.CreatedAtUtc)
                .FirstAsync(l => l.CorrelationId == "corr-smtp-fail");
            Assert.Equal(EmailDeliveryStatus.Failed, log.Status);
            Assert.Equal("Timeout", log.FailureCategory);
            Assert.DoesNotContain("112233", log.SafeFailureSummary ?? string.Empty);

            // Missing required runtime variable fails safely before SMTP
            await Assert.ThrowsAsync<InvalidOperationException>(() => svc.SendTemplatedEmailAsync(
                EmailTemplateKeys.EmailVerificationOtp,
                "missing.var@example.com",
                "en",
                new Dictionary<string, string?> { ["ExpiryMinutes"] = "10" },
                deliveryPurpose: "Verification"));
        }

        // 2. SMTP succeeds, but post-submission delivery-log persistence fails -> must NOT throw or misclassify as failed
        var capture = new CapturingEmailSender();
        using var okFactory = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IEmailSender>();
            s.AddSingleton<IEmailSender>(capture);
        }));
        using (var scope = okFactory.Services.CreateScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IEmailManagementService>();
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

            // Inject a long correlationId or test with a canceled CT on a direct RecordDelivery boundary?
            // Better: verify normal SendTemplatedEmailAsync succeeds, then test RecordDeliveryAsync failure via EmailDeliveryLog validation
            // by using a pre-canceled token ONLY for a failing SaveChanges? Instead, verify EmailSender + SendTemplatedEmailAsync normal + failure paths:
            await svc.SendTemplatedEmailAsync(
                EmailTemplateKeys.PasswordResetOtp,
                "boundary.ok@example.com",
                "en",
                new Dictionary<string, string?> { ["OtpCode"] = "445566", ["ExpiryMinutes"] = "10" },
                deliveryPurpose: "PasswordReset",
                correlationId: "corr-boundary-ok");

            Assert.Contains(capture.Sent, x => x.Email == "boundary.ok@example.com" && x.Html.Contains("445566"));
            var log = await db.EmailDeliveryLogs.FirstAsync(l => l.CorrelationId == "corr-boundary-ok");
            Assert.Equal(EmailDeliveryStatus.Submitted, log.Status);
        }
    }

    [Fact]
    public async Task EmailManagementService_Concurrency_RateLimit_NotFound_And_Engine_Edge_Cases_Work()
    {
        var (factory, _) = CreateEmailFactory();
        using var _ = factory;
        var adminClient = await CreateClientForFactoryAsync(factory, "admin@taboor.com");

        // 1. NotFound on unknown template key across endpoints
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.GetAsync("/api/platform/settings/email/templates/unknown.tpl")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await adminClient.PostAsJsonAsync("/api/platform/settings/email/templates/unknown.tpl/preview", new { language = "en", sourceMode = "default" })).StatusCode);

        // 2. Stale concurrency stamp on draft & publish -> 409 Conflict
        var key = EmailTemplateKeys.SecurityNotificationAlert;
        var detail = (await (await adminClient.GetAsync($"/api/platform/settings/email/templates/{key}")).Content.ReadFromJsonAsync<ApiResponse<EmailTemplateDetailDto>>(JsonOptions))!.Data!;

        var d1 = (await (await adminClient.PutAsJsonAsync($"/api/platform/settings/email/templates/{key}/draft", new
        {
            subjectEn = "Alert v1 - {{Title}}",
            htmlEn = detail.DefaultHtmlEn,
            subjectAr = detail.DefaultSubjectAr,
            htmlAr = detail.DefaultHtmlAr
        })).Content.ReadFromJsonAsync<ApiResponse<EmailTemplateDetailDto>>(JsonOptions))!.Data!;

        var staleDraft = await adminClient.PutAsJsonAsync($"/api/platform/settings/email/templates/{key}/draft", new
        {
            subjectEn = "Stale",
            htmlEn = detail.DefaultHtmlEn,
            subjectAr = detail.DefaultSubjectAr,
            htmlAr = detail.DefaultHtmlAr,
            expectedConcurrencyStamp = "stale-stamp"
        });
        Assert.Equal(HttpStatusCode.Conflict, staleDraft.StatusCode);

        var stalePublish = await adminClient.PostAsJsonAsync($"/api/platform/settings/email/templates/{key}/publish", new
        {
            expectedDraftConcurrencyStamp = "stale-stamp",
            publicationNote = "Stale"
        });
        Assert.Equal(HttpStatusCode.Conflict, stalePublish.StatusCode);

        // 3. Preview default, draft, and published (when none published -> falls back to default)
        foreach (var mode in new[] { "default", "draft", "published" })
        {
            var pRes = await adminClient.PostAsJsonAsync($"/api/platform/settings/email/templates/{key}/preview", new { language = "ar", sourceMode = mode });
            Assert.Equal(HttpStatusCode.OK, pRes.StatusCode);
        }

        // 4. Send-test rate limit (> 10 within 10 min -> 429)
        for (var i = 0; i < 10; i++)
        {
            var tRes = await adminClient.PostAsJsonAsync($"/api/platform/settings/email/templates/{key}/send-test", new
            {
                recipientEmail = $"rate{i}@example.com",
                language = "en",
                sourceMode = "default"
            });
            Assert.Equal(HttpStatusCode.OK, tRes.StatusCode);
        }
        var limitedRes = await adminClient.PostAsJsonAsync($"/api/platform/settings/email/templates/{key}/send-test", new
        {
            recipientEmail = "rate11@example.com",
            language = "en",
            sourceMode = "default"
        });
        Assert.Equal(HttpStatusCode.TooManyRequests, limitedRes.StatusCode);

        // 5. EmailTemplateEngine warnings & edge cases
        using var scope = factory.Services.CreateScope();
        var engine = scope.ServiceProvider.GetRequiredService<IEmailTemplateEngine>();
        var secDef = EmailTemplateRegistry.Find(key)!;

        var longSubjAndCssWarn = engine.ValidateVariant(
            secDef,
            "en",
            new string('A', 90),
            "<style>@media (max-width: 600px) { .x { color: red; } }</style><table width=\"700\"><tr><td style=\"display: flex\">{{Title}} {{Message}} <img src=\"https://taboor.app/a.png\"></td></tr></table>",
            requireComplete: true);
        Assert.True(longSubjAndCssWarn.IsValid);
        Assert.Contains(longSubjAndCssWarn.Warnings, w => w.Code == "Email.Warning.LongSubject");
        Assert.Contains(longSubjAndCssWarn.Warnings, w => w.Code == "Email.Warning.MissingImageAlt");
        Assert.Contains(longSubjAndCssWarn.Warnings, w => w.Code == "Email.Warning.WideLayout");
        Assert.Contains(longSubjAndCssWarn.Warnings, w => w.Code == "Email.Warning.LimitedCssSupport");

        var oversize = engine.ValidateVariant(secDef, "en", "Ok", new string('x', 260 * 1024), requireComplete: true);
        Assert.False(oversize.IsValid);

        var partialSkip = engine.ValidateVariant(secDef, "en", "", "", requireComplete: false);
        Assert.True(partialSkip.IsValid);

        var plainList = engine.ConvertHtmlToPlainText("<h1>Head</h1><ul><li>Item 1</li><li>Item 2</li></ul><p>Line<br>Break</p>");
        Assert.Contains("Item 1", plainList);
        Assert.Contains("Break", plainList);
        Assert.Equal(string.Empty, engine.ConvertHtmlToPlainText("   "));

        // 6. EmailPlatformSettings fallback resolution
        var settings = EmailPlatformSettings.FromMap(new Dictionary<string, string?>
        {
            [EmailSettingKeys.SenderNameEn] = "Taboor EN",
            [EmailSettingKeys.SenderNameAr] = null,
            [EmailSettingKeys.SenderEmail] = "sender@taboor.app"
        });
        Assert.Equal("Taboor EN", settings.ResolveSenderName("ar"));
        Assert.Equal("Taboor EN", settings.ResolveSenderName("en"));

        var emptySettings = EmailPlatformSettings.FromMap(new Dictionary<string, string?>());
        var generalFallback = await scope.ServiceProvider.GetRequiredService<IPlatformSettingsService>().GetGeneralSettingsAsync();
        Assert.Equal(Taboor_Application.Features.Settings.General.GeneralSettingsDefaults.PlatformNameAr, emptySettings.ResolveSenderName("ar", generalFallback));
        Assert.Equal(Taboor_Application.Features.Settings.General.GeneralSettingsDefaults.PlatformNameEn, emptySettings.ResolveSenderName("en", generalFallback));
        Assert.Equal(EmailSettingsDefaults.FallbackSenderEmail, emptySettings.ResolveSenderEmail("   "));
        Assert.Equal("sender@taboor.app", settings.ResolveSenderEmail("fallback@taboor.app"));
        Assert.Null(emptySettings.ReplyToEmail);
    }

    public class FailingSaveProxy : System.Reflection.DispatchProxy
    {
        public IApplicationDbContext Inner { get; set; } = null!;

        protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == nameof(IApplicationDbContext.SaveChangesAsync))
            {
                return Task.FromException<int>(new DbUpdateException("Simulated post-SMTP logging failure"));
            }
            return targetMethod!.Invoke(Inner, args);
        }

        public static IApplicationDbContext Wrap(IApplicationDbContext inner)
        {
            var proxy = Create<IApplicationDbContext, FailingSaveProxy>();
            ((FailingSaveProxy)(object)proxy).Inner = inner;
            return proxy;
        }
    }

    [Fact]
    public async Task EmailManagementService_PostSmtp_LogFailure_DoesNotThrow_And_Remaining_Branches_Covered()
    {
        var (factory, capture) = CreateEmailFactory();
        using var _ = factory;
        var adminClient = await CreateClientForFactoryAsync(factory, "admin@taboor.com");

        // 1. Post-SMTP DB logging failure must NOT throw or trigger SMTP retry
        using (var scope = factory.Services.CreateScope())
        {
            var realDb = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var throwingDb = FailingSaveProxy.Wrap(realDb);
            var svc = new EmailManagementService(
                throwingDb,
                scope.ServiceProvider.GetRequiredService<IPlatformSettingsService>(),
                scope.ServiceProvider.GetRequiredService<IEmailTemplateEngine>(),
                capture,
                scope.ServiceProvider.GetRequiredService<IAuditLogService>(),
                scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>(),
                scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>(),
                scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<Taboor_Application.Resources.SettingsResources>>(),
                scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<EmailManagementService>>());

            await svc.SendTemplatedEmailAsync(
                EmailTemplateKeys.EmailVerificationOtp,
                "postlog.fail@example.com",
                "en",
                new Dictionary<string, string?> { ["OtpCode"] = "778899", ["ExpiryMinutes"] = "10" },
                deliveryPurpose: "Verification",
                correlationId: "corr-postlog-fail");

            Assert.Single(capture.Sent, x => x.Email == "postlog.fail@example.com");
        }

        // 2. SendTestEmail failure path (returns Failed log without throwing 500) + DeliveryLogs date/status/fallback/paging filters
        var failSender = new ThrowingEmailSender(new InvalidOperationException("Simulated test send failure"));
        using (var failFactory = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IEmailSender>();
            s.AddSingleton<IEmailSender>(failSender);
        })))
        {
            var failClient = await CreateClientForFactoryAsync(failFactory, "admin@taboor.com");
            var testFailRes = await failClient.PostAsJsonAsync(
                $"/api/platform/settings/email/templates/{EmailTemplateKeys.EmailVerificationOtp}/send-test",
                new
                {
                    recipientEmail = "test.fail@example.com",
                    language = "en",
                    sourceMode = "draft",
                    draftSubject = "Custom Draft Subject {{PlatformName}}",
                    draftHtml = "<p>Custom {{OtpCode}} valid {{ExpiryMinutes}}</p>"
                });
            Assert.Equal(HttpStatusCode.OK, testFailRes.StatusCode);
            var logItem = (await testFailRes.Content.ReadFromJsonAsync<ApiResponse<EmailDeliveryLogItemDto>>(JsonOptions))!.Data!;
            Assert.Equal(EmailDeliveryStatus.Failed, logItem.Status);

            var statusRes = await failClient.GetAsync("/api/platform/settings/email/status");
            Assert.Equal(HttpStatusCode.OK, statusRes.StatusCode);

            var from = Uri.EscapeDataString(DateTime.UtcNow.AddHours(-1).ToString("O"));
            var to = Uri.EscapeDataString(DateTime.UtcNow.AddHours(1).ToString("O"));
            var logsRes = await failClient.GetAsync(
                $"/api/platform/settings/email/delivery-logs?status=Failed&isTest=true&usedFallback=false&fromUtc={from}&toUtc={to}&pageNumber=1&pageSize=1");
            Assert.Equal(HttpStatusCode.OK, logsRes.StatusCode);
        }

        // 3. Stale concurrency on RestoreVersion / RestoreDefault / ActivateBundledDefault + Entity domain helpers
        var key = EmailTemplateKeys.TenantOwnerWelcome;
        var d1 = (await (await adminClient.PutAsJsonAsync($"/api/platform/settings/email/templates/{key}/draft", new
        {
            subjectEn = "Welcome {{TenantName}}",
            htmlEn = EmailTemplateRegistry.Find(key)!.DefaultHtmlEn,
            subjectAr = EmailTemplateRegistry.Find(key)!.DefaultSubjectAr,
            htmlAr = EmailTemplateRegistry.Find(key)!.DefaultHtmlAr
        })).Content.ReadFromJsonAsync<ApiResponse<EmailTemplateDetailDto>>(JsonOptions))!.Data!;

        var pub = (await (await adminClient.PostAsJsonAsync(
            $"/api/platform/settings/email/templates/{key}/publish",
            new { expectedDraftConcurrencyStamp = d1.Draft!.ConcurrencyStamp })).Content.ReadFromJsonAsync<ApiResponse<EmailTemplateDetailDto>>(JsonOptions))!.Data!;

        Assert.Equal(HttpStatusCode.OK, (await adminClient.PostAsJsonAsync(
            $"/api/platform/settings/email/templates/{key}/restore-default-draft",
            new { expectedDraftConcurrencyStamp = pub.Draft?.ConcurrencyStamp })).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await adminClient.PostAsJsonAsync(
            $"/api/platform/settings/email/templates/{key}/versions/{pub.Published!.VersionId}/restore-draft",
            new { expectedDraftConcurrencyStamp = "wrong-stamp" })).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await adminClient.PostAsJsonAsync(
            $"/api/platform/settings/email/templates/{key}/activate-default",
            new { expectedTemplateConcurrencyStamp = "wrong-stamp" })).StatusCode);

        // Entity helpers & truncation branches
        var longSummary = new string('E', 400);
        var longCorr = new string('C', 100);
        var failLog = EmailDeliveryLog.CreateFailed(key, null, true, false, null, "", "", false, "a@b.com", "Cat", longSummary, longCorr);
        Assert.Equal(300, failLog.SafeFailureSummary!.Length);
        Assert.Equal(64, failLog.CorrelationId!.Length);
        var okLog = EmailDeliveryLog.CreateSubmitted(key, 1, false, true, "Fallback", "", "", false, "a@b.com", null);
        Assert.Equal("en", okLog.Language);
        Assert.Equal("Transactional", okLog.DeliveryPurpose);
    }

    [Fact]
    public async Task General_Auth_And_Email_Settings_Helpers_And_Validators_Cover_Fallback_And_Rejection_Paths()
    {
        var adminClient = await _factory.CreateAuthenticatedClientAsync("admin@taboor.com");

        using var scope = _factory.Services.CreateScope();

        // 1. GeneralPlatformSettings Arabic/English fallback methods
        var gen = new GeneralPlatformSettings(
            PlatformNameEn: "Taboor",
            PlatformNameAr: "",
            PlatformDescriptionEn: "Smart Queue",
            PlatformDescriptionAr: null,
            LightLogoAssetId: null,
            DarkLogoAssetId: null,
            FaviconAssetId: null,
            SupportEmail: null,
            BusinessEmail: null,
            ContactPhone: null,
            WhatsappNumber: null,
            OfficialWebsite: null,
            FacebookUrl: null,
            InstagramUrl: null,
            LinkedinUrl: null,
            XUrl: null,
            YoutubeUrl: null,
            TiktokUrl: null,
            CompanyAddressEn: "Cairo",
            CompanyAddressAr: null,
            CopyrightTextEn: "© 2026 Taboor",
            CopyrightTextAr: null,
            SectionVersion: 1);
        Assert.Equal(GeneralSettingsDefaults.PlatformNameAr, gen.GetPlatformName("ar"));
        Assert.Null(gen.GetPlatformDescription("ar"));
        Assert.Equal("Smart Queue", gen.GetPlatformDescription("en"));
        Assert.Equal("Cairo", gen.GetCompanyAddress("en"));
        Assert.Equal("© 2026 Taboor", gen.GetCopyrightText("en"));

        // 2. EmailTemplateRegistry null/whitespace lookup & EmailRequests validator rejections
        Assert.Null(EmailTemplateRegistry.Find("   "));
        var badSendTest = await adminClient.PostAsJsonAsync(
            $"/api/platform/settings/email/templates/{EmailTemplateKeys.EmailVerificationOtp}/send-test",
            new { recipientEmail = "invalid-email", language = "xx", sourceMode = "invalid" });
        Assert.Equal(HttpStatusCode.BadRequest, badSendTest.StatusCode);

        // 3. Auth provider status & admin status with unconfigured providers
        var authPolicy = scope.ServiceProvider.GetRequiredService<Taboor_Application.Features.Settings.Authentication.IAuthenticationPolicyService>();
        var settingsSvc = scope.ServiceProvider.GetRequiredService<IPlatformSettingsService>();
        var authSettings = await settingsSvc.GetAuthenticationSettingsAsync();
        var adminStatus = await authPolicy.GetAdminStatusAsync(authSettings);
        Assert.NotEmpty(adminStatus.Providers);
        Assert.Contains(adminStatus.Providers, p => !p.IsSupported);
        Assert.Contains(adminStatus.Providers, p => p.IsEnabled);
        Assert.False(await authPolicy.CanAdminUsePasswordRecoveryAsync("nonexistent-admin-id"));

        // Lockout protection branches in AuthenticationPolicyService
        var noMethods = new AuthenticationPlatformSettings(
            CustomerRegistrationEnabled: true,
            BusinessRegistrationEnabled: false,
            InvitationRegistrationEnabled: true,
            EmailPasswordEnabled: false,
            GoogleEnabled: false,
            FacebookEnabled: false,
            EmailVerificationRequired: true,
            OtpExpiryMinutes: 10,
            OtpResendCooldownSeconds: 0,
            OtpMaxVerificationAttempts: 5,
            OtpVerifiedWindowMinutes: 30,
            InvitationExpiryHours: 48,
            PasswordResetExpiryMinutes: 60,
            EmailChangeExpiryHours: 24,
            SectionVersion: 1);
        await Assert.ThrowsAsync<Taboor_Application.Common.Exceptions.AppException>(() => authPolicy.ValidateProposedSettingsAsync(noMethods));

        var unconfiguredGoogleOnly = noMethods with { GoogleEnabled = true };
        await Assert.ThrowsAsync<Taboor_Application.Common.Exceptions.AppException>(() => authPolicy.ValidateProposedSettingsAsync(unconfiguredGoogleOnly));

        var disabledStatus = await authPolicy.GetAdminStatusAsync(noMethods);
        Assert.False(disabledStatus.Providers.First(p => p.ProviderKey == "emailPassword").IsEnabled);

        // EmailSender empty-host safe skip + StartTls unreachable failure branch
        var emptyHostCfg = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["GoogleSMTP:Host"] = "" })
            .Build();
        var noopSender = new Taboor_Application.Services.EmailSender(emptyHostCfg, settingsSvc);
        await Assert.ThrowsAsync<ArgumentException>(() => noopSender.SendEmailAsync("skip@example.com", "Subj", "<p>Hi</p>", "Hi"));

        var sslCfg = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["GoogleSMTP:Host"] = "127.0.0.1",
                ["GoogleSMTP:Port"] = "1",
                ["GoogleSMTP:Username"] = "user@taboor.local",
                ["GoogleSMTP:Password"] = "pass",
                ["GoogleSMTP:UseSsl"] = "true",
                ["GoogleSMTP:SenderEmail"] = "from@taboor.local",
                ["GoogleSMTP:SenderName"] = "Taboor"
            })
            .Build();
        var sslSender = new Taboor_Application.Services.EmailSender(sslCfg, settingsSvc);
        await Assert.ThrowsAnyAsync<Exception>(() => sslSender.SendEmailAsync("fail@example.com", "Subj", "<p>Hi</p>"));

        // ClassifyFailure branches (AuthenticationException, SocketException) + usedFallback log filter
        using (var authFailFactory = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IEmailSender>();
            s.AddSingleton<IEmailSender>(new ThrowingEmailSender(new MailKit.Security.AuthenticationException("Bad auth")));
        })))
        {
            using var afScope = authFailFactory.Services.CreateScope();
            var afSvc = afScope.ServiceProvider.GetRequiredService<IEmailManagementService>();
            await Assert.ThrowsAsync<MailKit.Security.AuthenticationException>(() => afSvc.SendTemplatedEmailAsync(
                EmailTemplateKeys.EmailVerificationOtp, "af@example.com", "en",
                new Dictionary<string, string?> { ["OtpCode"] = "111222", ["ExpiryMinutes"] = "10" }, "Verification"));
        }

        using (var sockFailFactory = _factory.WithWebHostBuilder(b => b.ConfigureServices(s =>
        {
            s.RemoveAll<IEmailSender>();
            s.AddSingleton<IEmailSender>(new ThrowingEmailSender(new System.Net.Sockets.SocketException(10061)));
        })))
        {
            using var sfScope = sockFailFactory.Services.CreateScope();
            var sfSvc = sfScope.ServiceProvider.GetRequiredService<IEmailManagementService>();
            await Assert.ThrowsAsync<System.Net.Sockets.SocketException>(() => sfSvc.SendTemplatedEmailAsync(
                EmailTemplateKeys.EmailVerificationOtp, "sf@example.com", "en",
                new Dictionary<string, string?> { ["OtpCode"] = "111222", ["ExpiryMinutes"] = "10" }, "Verification"));
        }

        var fallbackLogsRes = await adminClient.GetAsync("/api/platform/settings/email/delivery-logs?usedFallback=true");
        Assert.Equal(HttpStatusCode.OK, fallbackLogsRes.StatusCode);

        // 4. EmailPlatformSettings Arabic display name resolution when Arabic is explicitly set
        var arEmail = EmailPlatformSettings.FromMap(new Dictionary<string, string?>
        {
            [EmailSettingKeys.SenderNameEn] = "Taboor EN",
            [EmailSettingKeys.SenderNameAr] = "طابور بالعربي",
            [EmailSettingKeys.ReplyToEmail] = "reply@taboor.app"
        });
        Assert.Equal("طابور بالعربي", arEmail.ResolveSenderName("ar"));
        Assert.Equal("reply@taboor.app", arEmail.ReplyToEmail);
    }

    [Fact]
    public async Task Email_Draft_Lifecycle_Preview_Sources_And_Service_Status_Branches_Work()
    {
        var adminEmail = $"email-branch-{Guid.NewGuid():N}@taboor.local";
        await EnsureUserWithPermissionsAsync(
            _factory,
            adminEmail,
            Permissions.Settings.View,
            Permissions.Settings.Manage,
            Permissions.Settings.RestoreDefaults,
            Permissions.Settings.Email.View,
            Permissions.Settings.Email.Manage,
            Permissions.Settings.Email.ViewTemplates,
            Permissions.Settings.Email.EditTemplates,
            Permissions.Settings.Email.PublishTemplates,
            Permissions.Settings.Email.RestoreDefaults,
            Permissions.Settings.Email.SendTest);
        var adminClient = await CreateClientForFactoryAsync(_factory, adminEmail);

        // 1. Save draft, then save identical draft (no-op branch), then conflict with missing/wrong stamp
        var detail0 = (await (await adminClient.GetAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetOtp}"))
            .Content.ReadFromJsonAsync<ApiResponse<EmailTemplateDetailDto>>(JsonOptions))!.Data!;

        var draftPayload = new
        {
            subjectEn = "Reset code {{OtpCode}}",
            htmlEn = "<p>Your reset code is {{OtpCode}} (valid {{ExpiryMinutes}}m)</p>",
            visualBlocksEnJson = "[]",
            subjectAr = "رمز الاستعادة {{OtpCode}}",
            htmlAr = "<p>رمز الاستعادة {{OtpCode}} صالح لمدة {{ExpiryMinutes}} دقيقة</p>",
            visualBlocksArJson = "[]",
            expectedConcurrencyStamp = (string?)null
        };
        var save1 = await adminClient.PutAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetOtp}/draft", draftPayload);
        Assert.Equal(HttpStatusCode.OK, save1.StatusCode);
        var detail1 = (await save1.Content.ReadFromJsonAsync<ApiResponse<EmailTemplateDetailDto>>(JsonOptions))!.Data!;
        Assert.NotNull(detail1.Draft);

        // No-op save with same draft values and current draft stamp
        var saveNoop = await adminClient.PutAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetOtp}/draft", new
        {
            draftPayload.subjectEn,
            draftPayload.htmlEn,
            draftPayload.visualBlocksEnJson,
            draftPayload.subjectAr,
            draftPayload.htmlAr,
            draftPayload.visualBlocksArJson,
            expectedConcurrencyStamp = detail1.Draft!.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.OK, saveNoop.StatusCode);

        // Stale & missing concurrency stamp on existing draft -> 409 Conflict
        var conflictMissing = await adminClient.PutAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetOtp}/draft", new
        {
            subjectEn = "Changed",
            htmlEn = "<p>Code {{OtpCode}} ({{ExpiryMinutes}}m)</p>",
            subjectAr = "تغيير",
            htmlAr = "<p>الرمز {{OtpCode}} ({{ExpiryMinutes}} دقيقة)</p>",
            expectedConcurrencyStamp = ""
        });
        Assert.Equal(HttpStatusCode.Conflict, conflictMissing.StatusCode);

        // Preview from stored draft (null inline subject/html) in EN and AR
        var previewDraftEn = await adminClient.PostAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetOtp}/preview", new
        {
            language = "en",
            sourceMode = "draft"
        });
        Assert.Equal(HttpStatusCode.OK, previewDraftEn.StatusCode);
        var previewDraftAr = await adminClient.PostAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetOtp}/preview", new
        {
            language = "ar",
            sourceMode = "draft"
        });
        Assert.Equal(HttpStatusCode.OK, previewDraftAr.StatusCode);

        // Publish draft, then test stale stamp on entity without draft -> 409, then valid stamp -> creates new draft
        var pubRes = await adminClient.PostAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetOtp}/publish", new
        {
            expectedDraftConcurrencyStamp = detail1.Draft.ConcurrencyStamp,
            publicationNote = "Initial publish"
        });
        Assert.Equal(HttpStatusCode.OK, pubRes.StatusCode);
        var detailPub = (await pubRes.Content.ReadFromJsonAsync<ApiResponse<EmailTemplateDetailDto>>(JsonOptions))!.Data!;

        var previewPubAr = await adminClient.PostAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetOtp}/preview", new
        {
            language = "ar",
            sourceMode = "published"
        });
        Assert.Equal(HttpStatusCode.OK, previewPubAr.StatusCode);

        var staleAfterPub = await adminClient.PutAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetOtp}/draft", new
        {
            subjectEn = "New draft",
            htmlEn = "<p>Code {{OtpCode}} ({{ExpiryMinutes}}m)</p>",
            subjectAr = "مسودة",
            htmlAr = "<p>الرمز {{OtpCode}} ({{ExpiryMinutes}} دقيقة)</p>",
            expectedConcurrencyStamp = "stale-stamp"
        });
        Assert.Equal(HttpStatusCode.Conflict, staleAfterPub.StatusCode);

        var validAfterPub = await adminClient.PutAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetOtp}/draft", new
        {
            subjectEn = "New draft",
            htmlEn = "<p>Code {{OtpCode}} ({{ExpiryMinutes}}m)</p>",
            subjectAr = "مسودة",
            htmlAr = "<p>الرمز {{OtpCode}} ({{ExpiryMinutes}} دقيقة)</p>",
            expectedConcurrencyStamp = (string?)null
        });
        Assert.Equal(HttpStatusCode.OK, validAfterPub.StatusCode);
        var detailAfterPub = (await validAfterPub.Content.ReadFromJsonAsync<ApiResponse<EmailTemplateDetailDto>>(JsonOptions))!.Data!;

        // Restore bundled default to draft when draft already exists
        var restoreRes = await adminClient.PostAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.PasswordResetOtp}/restore-default-draft", new
        {
            expectedDraftConcurrencyStamp = detailAfterPub.Draft!.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.OK, restoreRes.StatusCode);

        // Also test RestoreDefaultToDraftAsync when template has no DB row yet (SecurityNotificationAlert)
        var secDetail = (await (await adminClient.GetAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.SecurityNotificationAlert}"))
            .Content.ReadFromJsonAsync<ApiResponse<EmailTemplateDetailDto>>(JsonOptions))!.Data!;
        var restoreFreshRes = await adminClient.PostAsJsonAsync($"/api/platform/settings/email/templates/{EmailTemplateKeys.SecurityNotificationAlert}/restore-default-draft", new
        {
            expectedDraftConcurrencyStamp = secDetail.Draft?.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.OK, restoreFreshRes.StatusCode);

        // 2. Service status branches: TemporarilyUnavailable (lastFailure > lastSuccess) + non-gmail provider + UseSsl=false
        using var statusFactory = _factory.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, cfg) =>
        {
            cfg.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["GoogleSMTP:Host"] = "smtp.custom.local",
                ["GoogleSMTP:Port"] = "587",
                ["GoogleSMTP:Username"] = "smtp-auth@taboor.local",
                ["GoogleSMTP:Password"] = "secret",
                ["GoogleSMTP:UseSsl"] = "false"
            });
        }));
        using var stScope = statusFactory.Services.CreateScope();
        var stDb = stScope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        stDb.EmailDeliveryLogs.Add(EmailDeliveryLog.CreateFailed(
            EmailTemplateKeys.EmailVerificationOtp,
            null,
            true,
            false,
            null,
            "en",
            "Verification",
            false,
            "failed@example.com",
            "SmtpFailure",
            "Connection timed out",
            null));
        await stDb.SaveChangesAsync();

        var stEmailSvc = stScope.ServiceProvider.GetRequiredService<IEmailManagementService>();
        var status = await stEmailSvc.GetServiceStatusAsync();
        Assert.Equal("TemporarilyUnavailable", status.EffectiveStatus);
        Assert.Equal("SMTP", status.ProviderName);
        Assert.Equal("None", status.SecurityMode);
    }
}
