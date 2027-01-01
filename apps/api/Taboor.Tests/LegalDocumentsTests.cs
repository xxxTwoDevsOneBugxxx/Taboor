using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Taboor.Tests.TestInfrastructure;
using Taboor_Application.Common;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Settings.Legal;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Settings;
using Xunit;

namespace Taboor.Tests;

public class LegalDocumentsTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TaboorApiFactory _factory;

    public LegalDocumentsTests(TaboorApiFactory factory)
    {
        _factory = factory;
    }

    private async Task<(HttpClient Client, string Email)> CreateClientWithPermissionsAsync(params string[] permissions)
    {
        var email = $"legal-{Guid.NewGuid():N}@taboor.local";
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<ApplicationRole>>();

        var roleName = $"LegalRole_{Guid.NewGuid():N}";
        var role = ApplicationRole.CreateCustom(roleName, "Legal test role");
        await roleManager.CreateAsync(role);
        foreach (var perm in permissions.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            await roleManager.AddClaimAsync(role, new Claim(Permissions.ClaimType, perm));
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = "Legal Tester",
            PhoneNumber = $"+2010{Random.Shared.Next(10000000, 99999999)}",
            EmailConfirmed = true,
            IsActivated = true
        };
        await userManager.CreateAsync(user, "Test@1234");
        await userManager.AddToRoleAsync(user, roleName);

        var client = _factory.CreateClient();
        var jwt = await _factory.GenerateJwtForEmailAsync(email);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return (client, email);
    }

    [Fact]
    public async Task Legal_Documents_Sanitization_Versioning_History_PublicUrl_And_Acceptance_Work()
    {
        var (adminClient, _) = await CreateClientWithPermissionsAsync(
            Permissions.Settings.Legal.View,
            Permissions.Settings.Legal.Manage,
            Permissions.Settings.Legal.Publish,
            Permissions.Settings.Legal.ViewHistory,
            Permissions.Settings.Legal.RestoreVersion);

        var (userClient, _) = await CreateClientWithPermissionsAsync();
        var anonClient = _factory.CreateClient();

        // 1. Unpublished document returns 404 publicly
        var unpubRes = await anonClient.GetAsync("/api/public/legal/cookie-policy");
        Assert.Equal(HttpStatusCode.NotFound, unpubRes.StatusCode);

        // 2. Save draft with unsafe script/event/url -> sanitized
        var detail0 = (await (await adminClient.GetAsync("/api/platform/settings/legal/PrivacyPolicy"))
            .Content.ReadFromJsonAsync<ApiResponse<LegalDocumentDetailDto>>(JsonOptions))!.Data!;

        var draft1Res = await adminClient.PutAsJsonAsync("/api/platform/settings/legal/PrivacyPolicy/draft", new
        {
            titleEn = "Privacy Policy v1",
            titleAr = "سياسة الخصوصية 1",
            htmlEn = "<p onclick=\"alert(1)\">Safe EN</p><script>alert('xss')</script><a href=\"javascript:evil()\">Link</a>",
            htmlAr = "<p>نص آمن</p><iframe src=\"https://evil.test\"></iframe>",
            revisionType = "Minor",
            summary = "Initial draft",
            expectedConcurrencyStamp = detail0.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.OK, draft1Res.StatusCode);
        var draft1 = (await draft1Res.Content.ReadFromJsonAsync<ApiResponse<LegalDocumentDetailDto>>(JsonOptions))!.Data!;
        Assert.DoesNotContain("<script", draft1.DraftHtmlEn, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onclick", draft1.DraftHtmlEn, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("javascript:", draft1.DraftHtmlEn, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<iframe", draft1.DraftHtmlAr, StringComparison.OrdinalIgnoreCase);

        // Stale concurrency stamp -> 409 Conflict
        var conflictRes = await adminClient.PutAsJsonAsync("/api/platform/settings/legal/PrivacyPolicy/draft", new
        {
            titleEn = "Stale",
            titleAr = "قديم",
            htmlEn = "<p>x</p>",
            htmlAr = "<p>ي</p>",
            revisionType = "Minor",
            expectedConcurrencyStamp = "stale-stamp"
        });
        Assert.Equal(HttpStatusCode.Conflict, conflictRes.StatusCode);

        // 3. Publish v1 (Minor -> RequiresRenewedAcceptance = false)
        var pub1Res = await adminClient.PostAsJsonAsync("/api/platform/settings/legal/PrivacyPolicy/publish", new
        {
            expectedConcurrencyStamp = draft1.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.OK, pub1Res.StatusCode);
        var pub1 = (await pub1Res.Content.ReadFromJsonAsync<ApiResponse<LegalDocumentDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(1, pub1.ActiveVersionNumber);
        Assert.False(pub1.ActiveVersion!.RequiresRenewedAcceptance);

        // Public endpoint returns v1
        var publicRes = await anonClient.GetAsync("/api/public/legal/privacy-policy");
        Assert.Equal(HttpStatusCode.OK, publicRes.StatusCode);
        var publicDoc = (await publicRes.Content.ReadFromJsonAsync<ApiResponse<PublicLegalDocumentDto>>(JsonOptions))!.Data!;
        Assert.Equal(1, publicDoc.VersionNumber);

        // User records acceptance idempotently
        var acc1 = await userClient.PostAsJsonAsync("/api/legal/privacy-policy/accept", new { source = "web" });
        Assert.Equal(HttpStatusCode.OK, acc1.StatusCode);
        var acc2 = await userClient.PostAsJsonAsync("/api/legal/privacy-policy/accept", new { source = "web" });
        Assert.Equal(HttpStatusCode.OK, acc2.StatusCode);

        // 4. Save Major revision v2 and publish -> RequiresRenewedAcceptance = true, v1 remains immutable in history
        var draft2Res = await adminClient.PutAsJsonAsync("/api/platform/settings/legal/PrivacyPolicy/draft", new
        {
            titleEn = "Privacy Policy v2",
            titleAr = "سياسة الخصوصية 2",
            htmlEn = "<p>Updated major terms</p>",
            htmlAr = "<p>تحديث رئيسي</p>",
            revisionType = "Major",
            summary = "Major update",
            expectedConcurrencyStamp = pub1.ConcurrencyStamp
        });
        var draft2 = (await draft2Res.Content.ReadFromJsonAsync<ApiResponse<LegalDocumentDetailDto>>(JsonOptions))!.Data!;
        var pub2Res = await adminClient.PostAsJsonAsync("/api/platform/settings/legal/PrivacyPolicy/publish", new
        {
            expectedConcurrencyStamp = draft2.ConcurrencyStamp
        });
        var pub2 = (await pub2Res.Content.ReadFromJsonAsync<ApiResponse<LegalDocumentDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal(2, pub2.ActiveVersionNumber);
        Assert.True(pub2.ActiveVersion!.RequiresRenewedAcceptance);

        var history = (await (await adminClient.GetAsync("/api/platform/settings/legal/PrivacyPolicy/versions"))
            .Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<LegalDocumentVersionDto>>>(JsonOptions))!.Data!;
        Assert.Equal(2, history.Count);
        var v1 = history.Single(v => v.VersionNumber == 1);
        Assert.Equal(1, v1.AcceptanceCount);

        // 5. Restore v1 into draft
        var restoreRes = await adminClient.PostAsJsonAsync(
            $"/api/platform/settings/legal/PrivacyPolicy/versions/{v1.Id}/restore-draft",
            new { expectedConcurrencyStamp = pub2.ConcurrencyStamp });
        Assert.Equal(HttpStatusCode.OK, restoreRes.StatusCode);
        var restored = (await restoreRes.Content.ReadFromJsonAsync<ApiResponse<LegalDocumentDetailDto>>(JsonOptions))!.Data!;
        Assert.Equal("Privacy Policy v1", restored.DraftTitleEn);
    }

    [Fact]
    public async Task Legal_Documents_Validation_Summaries_Conflicts_And_NotFound_Paths_Work()
    {
        var (adminClient, _) = await CreateClientWithPermissionsAsync(
            Permissions.Settings.Legal.View,
            Permissions.Settings.Legal.Manage,
            Permissions.Settings.Legal.Publish,
            Permissions.Settings.Legal.ViewHistory,
            Permissions.Settings.Legal.RestoreVersion);
        var (userClient, _) = await CreateClientWithPermissionsAsync();
        var anonClient = _factory.CreateClient();

        // 1. List all summaries
        var sumRes = await adminClient.GetAsync("/api/platform/settings/legal");
        Assert.Equal(HttpStatusCode.OK, sumRes.StatusCode);
        var summaries = (await sumRes.Content.ReadFromJsonAsync<ApiResponse<IReadOnlyList<LegalDocumentSummaryDto>>>(JsonOptions))!.Data!;
        Assert.Equal(5, summaries.Count);

        // 2. Invalid public slug -> 404
        Assert.Equal(HttpStatusCode.NotFound, (await anonClient.GetAsync("/api/public/legal/non-existent-slug")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await userClient.PostAsJsonAsync("/api/legal/non-existent-slug/accept", new { source = "web" })).StatusCode);

        // 3. Publish RefundPolicy with no draft -> 400
        var refundDetail = (await (await adminClient.GetAsync("/api/platform/settings/legal/RefundPolicy"))
            .Content.ReadFromJsonAsync<ApiResponse<LegalDocumentDetailDto>>(JsonOptions))!.Data!;
        var pubNoDraft = await adminClient.PostAsJsonAsync("/api/platform/settings/legal/RefundPolicy/publish", new
        {
            expectedConcurrencyStamp = refundDetail.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.BadRequest, pubNoDraft.StatusCode);

        // 4. Empty title/html -> 400
        var emptyDraft = await adminClient.PutAsJsonAsync("/api/platform/settings/legal/RefundPolicy/draft", new
        {
            titleEn = "",
            titleAr = "استرداد",
            htmlEn = "<p>x</p>",
            htmlAr = "<p>ي</p>",
            revisionType = "Minor",
            expectedConcurrencyStamp = refundDetail.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.BadRequest, emptyDraft.StatusCode);

        // 5. Additional XSS vectors sanitized & publish conflict
        var xssDraftRes = await adminClient.PutAsJsonAsync("/api/platform/settings/legal/RefundPolicy/draft", new
        {
            titleEn = "Refund Policy",
            titleAr = "سياسة الاسترداد",
            htmlEn = "<style>body{display:none}</style><object data=\"x\"></object><p srcdoc=\"<script>\">OK</p><a href=\"vbscript:msgbox(1)\">vb</a>",
            htmlAr = "<p data-x=\"1\">موافق</p>",
            revisionType = "Minor",
            expectedConcurrencyStamp = refundDetail.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.OK, xssDraftRes.StatusCode);
        var xssDraft = (await xssDraftRes.Content.ReadFromJsonAsync<ApiResponse<LegalDocumentDetailDto>>(JsonOptions))!.Data!;
        Assert.DoesNotContain("<style", xssDraft.DraftHtmlEn, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<object", xssDraft.DraftHtmlEn, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("vbscript:", xssDraft.DraftHtmlEn, StringComparison.OrdinalIgnoreCase);

        var pubConflict = await adminClient.PostAsJsonAsync("/api/platform/settings/legal/RefundPolicy/publish", new
        {
            expectedConcurrencyStamp = "stale-stamp"
        });
        Assert.Equal(HttpStatusCode.Conflict, pubConflict.StatusCode);

        // 6. Restore unknown version -> 404
        var restoreMissing = await adminClient.PostAsJsonAsync(
            $"/api/platform/settings/legal/RefundPolicy/versions/{Guid.NewGuid()}/restore-draft",
            new { expectedConcurrencyStamp = xssDraft.ConcurrencyStamp });
        Assert.Equal(HttpStatusCode.NotFound, restoreMissing.StatusCode);

        // 7. Future effectiveAtUtc -> published but not publicly active until effective date
        var termsDetail = (await (await adminClient.GetAsync("/api/platform/settings/legal/TermsOfService"))
            .Content.ReadFromJsonAsync<ApiResponse<LegalDocumentDetailDto>>(JsonOptions))!.Data!;
        var futureDraftRes = await adminClient.PutAsJsonAsync("/api/platform/settings/legal/TermsOfService/draft", new
        {
            titleEn = "Future Terms",
            titleAr = "شروط مستقبلية",
            htmlEn = "<p>Future effective terms</p>",
            htmlAr = "<p>شروط مستقبلية</p>",
            revisionType = "Major",
            effectiveAtUtc = DateTime.UtcNow.AddDays(7),
            expectedConcurrencyStamp = termsDetail.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.OK, futureDraftRes.StatusCode);
        var futureDraft = (await futureDraftRes.Content.ReadFromJsonAsync<ApiResponse<LegalDocumentDetailDto>>(JsonOptions))!.Data!;
        var futurePubRes = await adminClient.PostAsJsonAsync("/api/platform/settings/legal/TermsOfService/publish", new
        {
            expectedConcurrencyStamp = futureDraft.ConcurrencyStamp
        });
        Assert.Equal(HttpStatusCode.OK, futurePubRes.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonClient.GetAsync("/api/public/legal/terms-of-service")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await userClient.PostAsJsonAsync("/api/legal/terms-of-service/accept", new { source = "web" })).StatusCode);
    }
}
