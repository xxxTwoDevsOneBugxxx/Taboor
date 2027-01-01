using System.Buffers.Binary;
using Microsoft.EntityFrameworkCore;
using Taboor_API.Services;
using Taboor_Application.Common.Options;
using Taboor_Application.Features.Tenants.Commands.CancelTenantSubscription;
using Taboor_Application.Features.Tenants.Commands.CreateTenant;
using Taboor_Application.Features.Tenants.Commands.Ownership;
using Taboor_Application.Features.Tenants.Commands.PermanentDeleteTenant;
using Taboor_Application.Features.Tenants.Commands.SuspendTenant;
using Taboor_Application.Features.Tenants.Commands.UpdateTenant;
using Taboor_Application.Features.Tenants.Common;
using Taboor_Domain.Entities;
using Taboor_Infrastructure.DB;
using Xunit;

namespace Taboor.Tests;

public class TenantsDomainAndValidatorsTests
{
    [Fact]
    public void SlugHelper_Normalizes_Arabic_English_And_Fallback()
    {
        Assert.Equal("al-amal-medical", TenantSlugHelper.NormalizeBaseSlug("Al-Amal Medical"));
        Assert.Equal("mrkz-alaml-altby", TenantSlugHelper.NormalizeBaseSlug("مركز الأمل الطبي"));
        Assert.Equal("company", TenantSlugHelper.NormalizeBaseSlug("!!!@@@###"));
    }

    [Fact]
    public async Task SlugHelper_Reserves_SoftDeleted_Slugs_And_Deduplicates()
    {
        await using var conn = new Microsoft.Data.Sqlite.SqliteConnection("DataSource=:memory:");
        await conn.OpenAsync();
        var opts = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlite(conn)
            .Options;
        await using var db = new ApplicationDbContext(opts);
        await db.Database.EnsureCreatedAsync();

        var t1 = Tenant.Create("Al Amal Clinic", "al-amal-clinic", "a@a.com", "01000000001");
        t1.SoftDelete("admin-1", "test");
        db.Tenants.Add(t1);
        await db.SaveChangesAsync();

        var nextSlug = await TenantSlugHelper.GenerateUniqueSlugAsync(db, "Al Amal Clinic", null, CancellationToken.None);
        Assert.Equal("al-amal-clinic-2", nextSlug);

        // Second collision increments to -3, and long name truncates safely
        var t2 = Tenant.Create("Al Amal Clinic", "al-amal-clinic-2", "b@b.com", "01000000002");
        db.Tenants.Add(t2);
        await db.SaveChangesAsync();
        Assert.Equal("al-amal-clinic-3", await TenantSlugHelper.GenerateUniqueSlugAsync(db, "Al Amal Clinic", null, CancellationToken.None));
        Assert.Equal("custom-pref-slug", await TenantSlugHelper.GenerateUniqueSlugAsync(db, "Al Amal Clinic", "custom-pref-slug", CancellationToken.None));
        var longSlug = await TenantSlugHelper.GenerateUniqueSlugAsync(db, new string('a', 150), null, CancellationToken.None);
        Assert.True(longSlug.Length <= 100);
    }

    [Fact]
    public void Tenant_Lifecycle_And_SoftDelete_Preserve_PreviousStatus()
    {
        var tenant = Tenant.Create(
            "Test Co",
            "test-co",
            "info@test.com",
            "01011112222",
            category: BusinessCategory.Healthcare,
            initialStatus: TenantStatus.Pending);

        Assert.Equal(TenantStatus.Pending, tenant.Status);
        Assert.False(tenant.IsDeleted);

        var stamp1 = tenant.ConcurrencyStamp;
        tenant.Activate();
        Assert.Equal(TenantStatus.Active, tenant.Status);
        Assert.NotEqual(stamp1, tenant.ConcurrencyStamp);

        tenant.Suspend("Policy violation", "admin-1");
        Assert.Equal(TenantStatus.Suspended, tenant.Status);
        Assert.Equal("Policy violation", tenant.SuspensionReason);
        Assert.NotNull(tenant.SuspendedAt);

        tenant.SoftDelete("admin-1", "Mistake");
        Assert.True(tenant.IsDeleted);
        Assert.Equal(TenantStatus.Suspended, tenant.PreviousStatusBeforeDelete);

        tenant.Restore();
        Assert.False(tenant.IsDeleted);
        Assert.Equal(TenantStatus.Suspended, tenant.Status);
        Assert.Null(tenant.DeletedAt);
    }

    [Fact]
    public void TenantDefaultsOptionsValidator_Validates_EgyptFirst_And_Invalid_Values()
    {
        var validator = new TenantDefaultsOptionsValidator();

        var ok = validator.Validate(null, new TenantDefaultsOptions
        {
            CountryCode = "EG",
            DefaultLanguage = "ar",
            TimeZone = "Africa/Cairo",
            Currency = "EGP"
        });
        Assert.True(ok.Succeeded);

        var bad = validator.Validate(null, new TenantDefaultsOptions
        {
            CountryCode = "EGY",
            DefaultLanguage = "fr",
            TimeZone = "Invalid/Zone_123",
            Currency = "EG"
        });
        Assert.False(bad.Succeeded);

        Assert.False(validator.Validate(null, new TenantDefaultsOptions { CountryCode = "", DefaultLanguage = "ar", TimeZone = "Africa/Cairo", Currency = "EGP" }).Succeeded);
        Assert.False(validator.Validate(null, new TenantDefaultsOptions { CountryCode = "EG", DefaultLanguage = "", TimeZone = "Africa/Cairo", Currency = "EGP" }).Succeeded);
        Assert.False(validator.Validate(null, new TenantDefaultsOptions { CountryCode = "EG", DefaultLanguage = "en", TimeZone = "", Currency = "EGP" }).Succeeded);
        Assert.False(validator.Validate(null, new TenantDefaultsOptions { CountryCode = "EG", DefaultLanguage = "ar", TimeZone = "Africa/Cairo", Currency = "" }).Succeeded);
        var emptyLogoCo = Tenant.Create("Co", "co", "c@c.com", "010", logoUrl: "  ", description: "  ", headquartersAddress: "  ", websiteUrl: "  ");
        emptyLogoCo.Suspend(" ", "admin");
        Assert.Equal(TenantStatus.Suspended, emptyLogoCo.Status);
        Assert.Null(emptyLogoCo.LogoUrl);
        Assert.Null(emptyLogoCo.Description);
        emptyLogoCo.UpdateLogo("  ");
        Assert.Null(emptyLogoCo.LogoUrl);
        emptyLogoCo.Restore(); // no-op when not deleted
        emptyLogoCo.Activate(); // no-op when already active
    }

    [Fact]
    public void TenantLogoStorage_Parses_Valid_Png_And_Rejects_Invalid_Bytes()
    {
        var png = new byte[32];
        png[0] = 0x89; png[1] = 0x50; png[2] = 0x4E; png[3] = 0x47;
        png[4] = 0x0D; png[5] = 0x0A; png[6] = 0x1A; png[7] = 0x0A;
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16, 4), 256);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20, 4), 256);

        Assert.True(TenantLogoStorage.TryReadImageInfo(png, out var ext, out var w, out var h));
        Assert.Equal(".png", ext);
        Assert.Equal(256, w);
        Assert.Equal(256, h);

        Assert.False(TenantLogoStorage.TryReadImageInfo("not-an-image"u8, out _, out _, out _));

        // Valid minimal JPEG SOF0 header (>= 24 bytes)
        var jpeg = new byte[24];
        jpeg[0] = 0xFF; jpeg[1] = 0xD8; jpeg[2] = 0xFF; jpeg[3] = 0xC0;
        jpeg[4] = 0x00; jpeg[5] = 0x0B; jpeg[6] = 0x08;
        jpeg[7] = 0x01; jpeg[8] = 0x00; // height = 256
        jpeg[9] = 0x02; jpeg[10] = 0x00; // width = 512
        Assert.True(TenantLogoStorage.TryReadImageInfo(jpeg, out var jExt, out var jW, out var jH));
        Assert.Equal(".jpg", jExt);
        Assert.Equal(512, jW);
        Assert.Equal(256, jH);

        // Valid minimal WebP VP8X header
        var webp = new byte[30];
        "RIFF"u8.CopyTo(webp);
        "WEBP"u8.CopyTo(webp.AsSpan(8));
        "VP8X"u8.CopyTo(webp.AsSpan(12));
        webp[24] = 0xFF; webp[25] = 0x00; webp[26] = 0x00; // width - 1 = 255 => 256
        webp[27] = 0xFF; webp[28] = 0x00; webp[29] = 0x00; // height - 1 = 255 => 256
        Assert.True(TenantLogoStorage.TryReadImageInfo(webp, out var wExt, out var wW, out var wH));
        Assert.Equal(".webp", wExt);
        Assert.Equal(256, wW);
        Assert.Equal(256, wH);

        // WebP VP8 lossy
        var vp8 = new byte[30];
        "RIFF"u8.CopyTo(vp8); "WEBP"u8.CopyTo(vp8.AsSpan(8)); "VP8 "u8.CopyTo(vp8.AsSpan(12));
        vp8[26] = 0x80; vp8[27] = 0x01; // 384
        vp8[28] = 0x80; vp8[29] = 0x01; // 384
        Assert.True(TenantLogoStorage.TryReadImageInfo(vp8, out _, out var vW, out var vH));
        Assert.Equal(384, vW);
        Assert.Equal(384, vH);

        // WebP VP8L lossless
        var vp8l = new byte[30];
        "RIFF"u8.CopyTo(vp8l); "WEBP"u8.CopyTo(vp8l.AsSpan(8)); "VP8L"u8.CopyTo(vp8l.AsSpan(12));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(vp8l.AsSpan(21, 4), (127u) | (127u << 14));
        Assert.True(TenantLogoStorage.TryReadImageInfo(vp8l, out _, out var lW, out var lH));
        Assert.Equal(128, lW);
        Assert.Equal(128, lH);

        // JPEG with APP0 segment skipped before SOF0
        var jpegApp0 = new byte[32];
        jpegApp0[0] = 0xFF; jpegApp0[1] = 0xD8;
        jpegApp0[2] = 0xFF; jpegApp0[3] = 0xE0; jpegApp0[4] = 0x00; jpegApp0[5] = 0x04; // len=4
        jpegApp0[8] = 0xFF; jpegApp0[9] = 0xC2; jpegApp0[10] = 0x00; jpegApp0[11] = 0x0B; jpegApp0[12] = 0x08;
        jpegApp0[13] = 0x01; jpegApp0[14] = 0x00; jpegApp0[15] = 0x01; jpegApp0[16] = 0x00;
        Assert.True(TenantLogoStorage.TryReadImageInfo(jpegApp0, out _, out var aW, out var aH));
        Assert.Equal(256, aW);
        Assert.Equal(256, aH);
    }

    [Fact]
    public void UsageCalculator_And_Validators_Enforce_Rules()
    {
        Assert.Equal("Unlimited", TenantUsageCalculator.BuildSupported("MaxBranches", 3, null).Status);
        Assert.Equal("Normal", TenantUsageCalculator.BuildSupported("MaxBranches", 2, 10).Status);
        Assert.Equal("NearLimit", TenantUsageCalculator.BuildSupported("MaxBranches", 8, 10).Status);
        Assert.Equal("AtLimit", TenantUsageCalculator.BuildSupported("MaxBranches", 10, 10).Status);
        Assert.Equal("OverLimit", TenantUsageCalculator.BuildSupported("MaxBranches", 12, 10).Status);
        Assert.Equal("Unavailable", TenantUsageCalculator.BuildUnsupported("MaxCounters", 5).Status);
        Assert.False(TenantUsageCalculator.BuildUnsupported("MaxCounters", 5).IsSupported);

        Assert.False(new SuspendTenantValidator().Validate(new SuspendTenantCommand(Guid.NewGuid(), "ab")).IsValid);
        Assert.True(new SuspendTenantValidator().Validate(new SuspendTenantCommand(Guid.NewGuid(), "Valid reason")).IsValid);
        Assert.False(new CancelTenantSubscriptionValidator().Validate(new CancelTenantSubscriptionCommand(Guid.NewGuid(), "")).IsValid);
        Assert.True(new CancelTenantSubscriptionValidator().Validate(new CancelTenantSubscriptionCommand(Guid.NewGuid(), "Valid reason")).IsValid);
        Assert.False(new PermanentDeleteTenantValidator().Validate(new PermanentDeleteTenantCommand(Guid.NewGuid(), "")).IsValid);
        Assert.True(new PermanentDeleteTenantValidator().Validate(new PermanentDeleteTenantCommand(Guid.NewGuid(), "my-co")).IsValid);
        Assert.False(new TransferTenantOwnershipValidator().Validate(new TransferTenantOwnershipCommand(Guid.NewGuid(), "u1", null, TenantRole.Owner)).IsValid);
        Assert.True(new TransferTenantOwnershipValidator().Validate(new TransferTenantOwnershipCommand(Guid.NewGuid(), "u1", "u2", TenantRole.Admin)).IsValid);
        Assert.False(new Taboor_Application.Features.Tenants.Commands.ActivateTenant.ActivateTenantValidator()
            .Validate(new Taboor_Application.Features.Tenants.Commands.ActivateTenant.ActivateTenantCommand(Guid.Empty)).IsValid);
        Assert.True(new Taboor_Application.Features.Tenants.Commands.ActivateTenant.ActivateTenantValidator()
            .Validate(new Taboor_Application.Features.Tenants.Commands.ActivateTenant.ActivateTenantCommand(Guid.NewGuid())).IsValid);
        Assert.False(new SuspendTenantValidator().Validate(new SuspendTenantCommand(Guid.Empty, "Valid reason")).IsValid);
        Assert.False(new CancelTenantSubscriptionValidator().Validate(new CancelTenantSubscriptionCommand(Guid.Empty, "Valid")).IsValid);
        Assert.False(new PermanentDeleteTenantValidator().Validate(new PermanentDeleteTenantCommand(Guid.Empty, "slug")).IsValid);
        Assert.False(new TransferTenantOwnershipValidator().Validate(new TransferTenantOwnershipCommand(Guid.Empty, "", "u2", TenantRole.Admin)).IsValid);
        Assert.Equal("company", TenantSlugHelper.NormalizeBaseSlug("   "));
        Assert.False(new CreateTenantValidator().Validate(new CreateTenantCommand(
            "", null, "bad", "", null, "", "bad", "", null, null, Category: BusinessCategory.Unspecified)).IsValid);
        Assert.False(new UpdateTenantValidator().Validate(new UpdateTenantCommand(
            Guid.NewGuid(), "Name", "ok@ok.com", "0100", LogoUrl: "ftp://bad.com/a.png")).IsValid);
        Assert.False(new UpdateTenantValidator().Validate(new UpdateTenantCommand(
            Guid.NewGuid(), "", "bad", "", WebsiteUrl: "ftp://bad")).IsValid);
        Assert.True(new UpdateTenantValidator().Validate(new UpdateTenantCommand(
            Guid.NewGuid(), "Valid Name", "ok@ok.com", "0100112233", LogoUrl: "/uploads/logos/a.png", Category: BusinessCategory.Retail, Description: "Desc", HeadquartersAddress: "Cairo", WebsiteUrl: "http://ok.com")).IsValid);
        Assert.False(new UpdateTenantValidator().Validate(new UpdateTenantCommand(
            Guid.NewGuid(), "Valid Name", "ok@ok.com", "0100112233", LogoUrl: "http://ok.com/a.png", Category: BusinessCategory.Unspecified)).IsValid);
        Assert.True(new Taboor_Application.Features.Tenants.Commands.UpdateMyTenant.UpdateMyTenantValidator()
            .Validate(new Taboor_Application.Features.Tenants.Commands.UpdateMyTenant.UpdateMyTenantCommand(
                "Valid", "ok@ok.com", "0100112233", "https://ok.com/l.png")).IsValid);
        Assert.False(new Taboor_Application.Features.Tenants.Commands.Members.AddOrInviteTenantMemberValidator()
            .Validate(new Taboor_Application.Features.Tenants.Commands.Members.AddOrInviteTenantMemberCommand(
                Guid.Empty, TenantRole.Staff, null, null, "", "bad", "")).IsValid);
        Assert.True(new Taboor_Application.Features.Tenants.Commands.Members.AddOrInviteTenantMemberValidator()
            .Validate(new Taboor_Application.Features.Tenants.Commands.Members.AddOrInviteTenantMemberCommand(
                Guid.NewGuid(), TenantRole.Admin, "Lead", "u-1")).IsValid);
        Assert.True(new Taboor_Application.Features.Tenants.Commands.Members.AddOrInviteTenantMemberValidator()
            .Validate(new Taboor_Application.Features.Tenants.Commands.Members.AddOrInviteTenantMemberCommand(
                Guid.NewGuid(), TenantRole.Staff, "Staff", null, "John", "john@co.eg", "0100112233")).IsValid);
        Assert.True(new CreateTenantValidator().Validate(new CreateTenantCommand(
            "Valid", null, "ok@ok.com", "0100112233", "https://ok.com/l.png", "Owner", "own@ok.com", "0100112244", null, 1, Category: BusinessCategory.Banking)).IsValid);
        Assert.True(new CreateTenantValidator().Validate(new CreateTenantCommand(
            "Valid", "valid-slug", "ok@ok.com", "0100112233", "/uploads/logos/l.png", "Owner", "own@ok.com", "0100112244", "CEO", 1, Category: BusinessCategory.Banking, Description: "Desc", HeadquartersAddress: "Cairo", WebsiteUrl: "https://ok.com")).IsValid);
        Assert.False(new CreateTenantValidator().Validate(new CreateTenantCommand(
            "Valid", "BAD SLUG!", "ok@ok.com", "0100112233", "ftp://bad", "Owner", "own@ok.com", "0100112244", null, 1, Category: BusinessCategory.Banking, WebsiteUrl: "ftp://bad")).IsValid);
        Assert.True(new Taboor_Application.Features.Tenants.Commands.ChangeTenantPlan.ChangeTenantPlanValidator()
            .Validate(new Taboor_Application.Features.Tenants.Commands.ChangeTenantPlan.ChangeTenantPlanCommand(
                Guid.NewGuid(), 1, BillingCycle.Monthly, CustomDays: 30)).IsValid);
        Assert.True(new Taboor_Application.Features.Tenants.Commands.RenewTenantSubscription.RenewTenantSubscriptionValidator()
            .Validate(new Taboor_Application.Features.Tenants.Commands.RenewTenantSubscription.RenewTenantSubscriptionCommand(
                Guid.NewGuid(), BillingCycle.Yearly, CustomDays: 365, ExpectedConcurrencyStamp: "stamp-1")).IsValid);
        Assert.False(new Taboor_Application.Features.Tenants.Commands.RenewTenantSubscription.RenewTenantSubscriptionValidator()
            .Validate(new Taboor_Application.Features.Tenants.Commands.RenewTenantSubscription.RenewTenantSubscriptionCommand(
                Guid.NewGuid(), BillingCycle.Yearly, CustomDays: 365, ExpectedConcurrencyStamp: null)).IsValid);
        Assert.False(new Taboor_Application.Features.Tenants.Commands.RenewTenantSubscription.RenewTenantSubscriptionValidator()
            .Validate(new Taboor_Application.Features.Tenants.Commands.RenewTenantSubscription.RenewTenantSubscriptionCommand(
                Guid.NewGuid(), BillingCycle.Yearly, CustomDays: 365, ExpectedConcurrencyStamp: "   ")).IsValid);
        Assert.True(new Taboor_Application.Features.Tenants.Queries.GetAllTenants.GetAllTenantsValidator()
            .Validate(new Taboor_Application.Features.Tenants.Queries.GetAllTenants.GetAllTenantsQuery(
                PageNumber: 1, PageSize: 10)).IsValid);
        Assert.False(new Taboor_Application.Features.Tenants.Commands.UpdateMyTenant.UpdateMyTenantValidator()
            .Validate(new Taboor_Application.Features.Tenants.Commands.UpdateMyTenant.UpdateMyTenantCommand(
                "", "bad-email", "", "ftp://bad")).IsValid);
        Assert.False(new Taboor_Application.Features.Tenants.Commands.ChangeTenantPlan.ChangeTenantPlanValidator()
            .Validate(new Taboor_Application.Features.Tenants.Commands.ChangeTenantPlan.ChangeTenantPlanCommand(
                Guid.Empty, 0)).IsValid);
        Assert.False(new Taboor_Application.Features.Tenants.Commands.RenewTenantSubscription.RenewTenantSubscriptionValidator()
            .Validate(new Taboor_Application.Features.Tenants.Commands.RenewTenantSubscription.RenewTenantSubscriptionCommand(
                Guid.Empty, CustomDays: -5)).IsValid);
        Assert.False(new Taboor_Application.Features.Tenants.Queries.GetAllTenants.GetAllTenantsValidator()
            .Validate(new Taboor_Application.Features.Tenants.Queries.GetAllTenants.GetAllTenantsQuery(
                PageNumber: 0, PageSize: 500)).IsValid);

        var t = Tenant.Create("Touch Co", "touch-co", "t@t.com", "01012345678");
        var oldStamp = t.ConcurrencyStamp;
        t.UpdateLogo("/uploads/tenants/test.png");
        Assert.Equal("/uploads/tenants/test.png", t.LogoUrl);
        Assert.NotEqual(oldStamp, t.ConcurrencyStamp);
        t.UpdateProfile("  Touch Co 2  ", " t2@t.com ", " 010999 ", null, BusinessCategory.Retail, " desc ", " addr ", " https://t.com ");
        Assert.Equal("Touch Co 2", t.Name);
        Assert.Equal("desc", t.Description);
        t.UpdateProfile("Touch Co 2", "t2@t.com", "010999", null, BusinessCategory.Retail, null, null, null);
        Assert.Null(t.Description);
    }

    [Fact]
    public async Task TenantLogoStorage_SaveLogoAsync_Handles_Empty_Oversized_And_Edge_Formats()
    {
        // Short buffer & bad WebP subtype & bad JPEG segment
        Assert.False(TenantLogoStorage.TryReadImageInfo(new byte[10], out _, out _, out _));

        var badWebp = new byte[30];
        "RIFF"u8.CopyTo(badWebp); "WEBP"u8.CopyTo(badWebp.AsSpan(8)); "VP8Z"u8.CopyTo(badWebp.AsSpan(12));
        Assert.False(TenantLogoStorage.TryReadImageInfo(badWebp, out _, out _, out _));

        var jpegSkipMarkers = new byte[30];
        jpegSkipMarkers[0] = 0xFF; jpegSkipMarkers[1] = 0xD8;
        jpegSkipMarkers[2] = 0xFF; jpegSkipMarkers[3] = 0x00;
        jpegSkipMarkers[4] = 0x00; // non-0xFF byte skipped
        jpegSkipMarkers[5] = 0xFF; jpegSkipMarkers[6] = 0xD9; // EOI skipped
        Assert.False(TenantLogoStorage.TryReadImageInfo(jpegSkipMarkers, out _, out _, out _));

        var jpegBadSeg = new byte[30];
        jpegBadSeg[0] = 0xFF; jpegBadSeg[1] = 0xD8;
        jpegBadSeg[2] = 0xFF; jpegBadSeg[3] = 0xE1;
        jpegBadSeg[4] = 0x00; jpegBadSeg[5] = 0x01; // segmentLength < 2
        Assert.False(TenantLogoStorage.TryReadImageInfo(jpegBadSeg, out _, out _, out _));

        var env = new FakeWebHostEnv(Path.Combine(Path.GetTempPath(), $"taboor-logo-test-{Guid.NewGuid():N}"));
        try
        {
            await Assert.ThrowsAnyAsync<Exception>(() => TenantLogoStorage.SaveLogoAsync(null!, env, CancellationToken.None));

            var emptyFile = new Microsoft.AspNetCore.Http.FormFile(new MemoryStream(), 0, 0, "file", "empty.png");
            await Assert.ThrowsAnyAsync<Exception>(() => TenantLogoStorage.SaveLogoAsync(emptyFile, env, CancellationToken.None));

            var hugeFile = new Microsoft.AspNetCore.Http.FormFile(new MemoryStream(), 0, TenantLogoStorage.MaxFileSizeBytes + 1, "file", "huge.png");
            await Assert.ThrowsAnyAsync<Exception>(() => TenantLogoStorage.SaveLogoAsync(hugeFile, env, CancellationToken.None));

            // Save with null WebRootPath (falls back to ContentRootPath/wwwroot)
            var png = new byte[32];
            png[0] = 0x89; png[1] = 0x50; png[2] = 0x4E; png[3] = 0x47;
            png[4] = 0x0D; png[5] = 0x0A; png[6] = 0x1A; png[7] = 0x0A;
            BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16, 4), 128);
            BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20, 4), 128);
            var validFile = new Microsoft.AspNetCore.Http.FormFile(new MemoryStream(png), 0, png.Length, "file", "ok.png");
            var savedUrl = await TenantLogoStorage.SaveLogoAsync(validFile, env, CancellationToken.None);
            Assert.StartsWith("/uploads/logos/", savedUrl);

            // Save with explicit WebRootPath
            env.WebRootPath = Path.Combine(env.ContentRootPath, "customroot");
            var savedUrl2 = await TenantLogoStorage.SaveLogoAsync(validFile, env, CancellationToken.None);
            Assert.StartsWith("/uploads/logos/", savedUrl2);

            // UsageCalculator boundary checks
            Assert.Equal("AtLimit", TenantUsageCalculator.BuildSupported("MaxStaff", 0, 0).Status);
            Assert.Equal("NearLimit", TenantUsageCalculator.BuildSupported("MaxStaff", 4, 5).Status);
            Assert.Equal("Normal", TenantUsageCalculator.BuildSupported("MaxStaff", 1, 100).Status);
        }
        finally
        {
            if (Directory.Exists(env.ContentRootPath))
            {
                Directory.Delete(env.ContentRootPath, recursive: true);
            }
        }
    }

    private sealed class FakeWebHostEnv(string contentRoot) : Microsoft.AspNetCore.Hosting.IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Taboor.Tests";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
        public string ContentRootPath { get; set; } = contentRoot;
        public string EnvironmentName { get; set; } = "Test";
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = null!;
        public string WebRootPath { get; set; } = string.Empty;
    }
}
