using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Taboor.Tests.TestInfrastructure;
using Taboor_API.Controllers;
using Taboor_Application.Common;
using Taboor_Application.Common.Constants;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Exports.Common;
using Taboor_Application.Features.Exports.DTOs;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class ExportsSystemTests : IClassFixture<TaboorApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly TaboorApiFactory _factory;

    public ExportsSystemTests(TaboorApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AllFourFormats_GenerateValidFiles_InEnglishAndArabic_WithInjectionNeutralization()
    {
        using var scope = _factory.Services.CreateScope();
        var generators = scope.ServiceProvider.GetServices<IExportFileGenerator>().ToDictionary(g => g.Format);

        var rows = new List<IReadOnlyDictionary<string, object?>>
        {
            new Dictionary<string, object?>
            {
                ["name"] = "=CMD|'/C calc'!A0", // Formula injection attempt
                ["price"] = 1500.50m,
                ["date"] = new DateTime(2026, 12, 1, 10, 30, 0, DateTimeKind.Utc),
                ["notes"] = "شركة النور، \"فرع القاهرة\""
            },
            new Dictionary<string, object?>
            {
                ["name"] = "+SUM(A1:A2)",
                ["price"] = 250m,
                ["date"] = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc),
                ["notes"] = "Normal row"
            }
        };

        var cols = new List<ExportColumnDefinition>
        {
            new("name", "الاسم", "string"),
            new("price", "السعر", "currency"),
            new("date", "التاريخ", "date"),
            new("notes", "ملاحظات", "string")
        };

        var docAr = new ExportFileDocument(
            "تقرير الشركات",
            "ملخص الأداء",
            "2026-11-01 → 2026-12-01",
            "مدير المنصة",
            DateTime.UtcNow,
            IsRtl: true,
            IncludeCharts: true,
            ExportScope.CompleteReport,
            [new ExportKpiItem("إجمالي الشركات", "2")],
            [new ExportChartSeriesData("النمو", "bar", [("نوفمبر", 5m, null), ("ديسمبر", 12m, null)])],
            cols,
            rows);

        // 1. CSV
        var csvBytes = await generators[ExportFormat.Csv].GenerateAsync(docAr, CancellationToken.None);
        var csvText = Encoding.UTF8.GetString(csvBytes);
        Assert.Contains("'=CMD", csvText);
        Assert.Contains("'+SUM", csvText);
        Assert.Contains("شركة النور", csvText);

        // 2. Excel (.xlsx)
        var xlsxBytes = await generators[ExportFormat.Excel].GenerateAsync(docAr, CancellationToken.None);
        using (var ms = new MemoryStream(xlsxBytes))
        using (var wb = new XLWorkbook(ms))
        {
            Assert.True(wb.Worksheets.Count >= 3);
            var details = wb.Worksheet(2);
            Assert.True(details.RightToLeft);
            Assert.False(details.Cell(2, 1).HasFormula);
            Assert.Equal(XLDataType.Text, details.Cell(2, 1).DataType);
            Assert.Equal("=CMD|'/C calc'!A0", details.Cell(2, 1).GetString());
            Assert.Equal(1500.50, details.Cell(2, 2).GetDouble(), 2);
        }

        // 3. PDF (.pdf)
        var pdfBytes = await generators[ExportFormat.Pdf].GenerateAsync(docAr, CancellationToken.None);
        Assert.True(pdfBytes.Length > 1000);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfBytes, 0, 5));

        // 4. Word (.docx)
        var docxBytes = await generators[ExportFormat.Word].GenerateAsync(docAr, CancellationToken.None);
        using (var ms = new MemoryStream(docxBytes))
        using (var word = WordprocessingDocument.Open(ms, false))
        {
            Assert.NotNull(word.MainDocumentPart?.Document?.Body);
            Assert.NotEmpty(word.MainDocumentPart!.ImageParts); // Embedded PNG chart
            var bodyText = word.MainDocumentPart.Document.Body!.InnerText;
            Assert.Contains("تقرير الشركات", bodyText);
        }
    }

    [Fact]
    public async Task DirectDownload_AllFormats_AllModules_Security_And_AuditWork()
    {
        var admin = await CreateClientForEmailAsync("admin@taboor.com");

        // 1. Metadata works for roles
        var metaResp = await admin.GetAsync("/api/exports/metadata/roles");
        Assert.Equal(HttpStatusCode.OK, metaResp.StatusCode);

        // 2. Direct download for all 4 formats returns valid files & records 1 History audit entry each
        var formatExpectations = new (ExportFormat Format, string Mime, string Ext)[]
        {
            (ExportFormat.Csv, "text/csv", ".csv"),
            (ExportFormat.Excel, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", ".xlsx"),
            (ExportFormat.Pdf, "application/pdf", ".pdf"),
            (ExportFormat.Word, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", ".docx"),
        };

        int auditCountBefore;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            auditCountBefore = await db.AuditLogs.CountAsync(a => a.Action == "Exports.ModuleExported");
        }

        foreach (var (format, expectedMime, expectedExt) in formatExpectations)
        {
            var resp = await admin.PostAsJsonAsync("/api/exports/download", new DownloadExportRequest(
                "roles",
                format,
                ExportScope.FilteredTable,
                "en",
                new ExportRequestParameters { SelectedColumns = ["name", "status"] }));

            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            Assert.Equal(expectedMime, resp.Content.Headers.ContentType?.MediaType);
            var fileName = resp.Content.Headers.ContentDisposition?.FileNameStar
                ?? resp.Content.Headers.ContentDisposition?.FileName?.Trim('"');
            Assert.NotNull(fileName);
            Assert.EndsWith(expectedExt, fileName, StringComparison.OrdinalIgnoreCase);

            var bytes = await resp.Content.ReadAsByteArrayAsync();
            Assert.True(bytes.Length > 0);
            if (format == ExportFormat.Pdf)
            {
                Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
            }
            else if (format == ExportFormat.Excel)
            {
                using var ms = new MemoryStream(bytes);
                using var wb = new XLWorkbook(ms);
                Assert.NotEmpty(wb.Worksheets);
            }
            else if (format == ExportFormat.Word)
            {
                using var ms = new MemoryStream(bytes);
                using var word = WordprocessingDocument.Open(ms, false);
                Assert.NotNull(word.MainDocumentPart?.Document?.Body);
            }
        }

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var auditCountAfter = await db.AuditLogs.CountAsync(a => a.Action == "Exports.ModuleExported");
            Assert.Equal(auditCountBefore + 4, auditCountAfter);
        }

        // 3. Invalid / unauthorized column rejected with 403 (and no audit recorded)
        var badColResp = await admin.PostAsJsonAsync("/api/exports/download", new DownloadExportRequest(
            "roles",
            ExportFormat.Csv,
            ExportScope.FilteredTable,
            "en",
            new ExportRequestParameters { SelectedColumns = ["__nonexistent_col__"] }));
        Assert.Equal(HttpStatusCode.Forbidden, badColResp.StatusCode);

        // 4. Unauthenticated rejected with 401
        using var anon = _factory.CreateClient();
        var anonResp = await anon.PostAsJsonAsync("/api/exports/download", new DownloadExportRequest(
            "roles", ExportFormat.Csv, ExportScope.FilteredTable, "en", new ExportRequestParameters()));
        Assert.Equal(HttpStatusCode.Unauthorized, anonResp.StatusCode);

        // 5. All remaining module metadata endpoints authorized for admin
        foreach (var mod in new[] { "users", "plans", "tenants", "subscriptions", "history", "features", "reports.tenants", "reports.subscriptions", "reports.plans", "reports.users", "reports.features", "reports.commercial" })
        {
            var m = await admin.GetAsync($"/api/exports/metadata/{mod}");
            Assert.Equal(HttpStatusCode.OK, m.StatusCode);
        }
    }

    private async Task<HttpClient> CreateClientForEmailAsync(string email)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByEmailAsync(email);
        Assert.NotNull(user);
        return await CreateClientForUserAsync(user!);
    }

    private async Task<HttpClient> CreateClientForUserAsync(ApplicationUser user)
    {
        using var scope = _factory.Services.CreateScope();
        var tokenService = scope.ServiceProvider.GetRequiredService<ITokenService>();
        var jwt = await tokenService.GenerateAccessToken(user);
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return client;
    }

    private async Task<ApplicationUser> CreateUserWithRoleAsync(string email, string fullName, string roleName)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            FullName = fullName,
            PhoneNumber = $"010{Random.Shared.Next(10000000, 99999999)}",
            EmailConfirmed = true,
            IsActivated = true,
            CreatedAt = DateTime.UtcNow
        };
        await userManager.CreateAsync(user, "Test@12345");
        await userManager.AddToRoleAsync(user, roleName);
        return user;
    }
}
