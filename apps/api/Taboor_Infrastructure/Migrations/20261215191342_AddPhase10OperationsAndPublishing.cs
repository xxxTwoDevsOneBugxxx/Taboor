using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPhase10OperationsAndPublishing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "LegalDocumentAcceptances",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LegalDocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LegalDocumentVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Category = table.Column<int>(type: "int", nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    AcceptedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Source = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LegalDocumentAcceptances", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LegalDocuments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Category = table.Column<int>(type: "int", nullable: false),
                    ActiveVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActiveVersionNumber = table.Column<int>(type: "int", nullable: true),
                    DraftTitleEn = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    DraftTitleAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    DraftHtmlEn = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    DraftHtmlAr = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    DraftRevisionType = table.Column<int>(type: "int", nullable: false),
                    DraftEffectiveAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DraftSummary = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedByUserId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    UpdatedByDisplayName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LegalDocuments", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MobileAppReleasePolicies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Platform = table.Column<int>(type: "int", nullable: false),
                    LatestVersion = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    MinimumSupportedVersion = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    BuildNumber = table.Column<int>(type: "int", nullable: true),
                    UpdatePolicy = table.Column<int>(type: "int", nullable: false),
                    StoreUrl = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ReleaseNotesEn = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    ReleaseNotesAr = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    UpdateMessageEn = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    UpdateMessageAr = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ScheduledAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ActivatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CanceledAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    StoreAvailabilityConfirmed = table.Column<bool>(type: "bit", nullable: false),
                    StoreConfirmedByUserId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    StoreConfirmedByDisplayName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    StoreConfirmedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    CreatedByDisplayName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MobileAppReleasePolicies", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PlatformAnnouncements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TitleEn = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    TitleAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ContentEn = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    ContentAr = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    TargetAudience = table.Column<int>(type: "int", nullable: false),
                    TargetCompanyIdsJson = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    TargetPlanIdsJson = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    SendInApp = table.Column<bool>(type: "bit", nullable: false),
                    SendEmail = table.Column<bool>(type: "bit", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ScheduledAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    PublishedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CanceledAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    EstimatedRecipientCount = table.Column<int>(type: "int", nullable: false),
                    TargetRecipientCount = table.Column<int>(type: "int", nullable: false),
                    InAppDeliveredCount = table.Column<int>(type: "int", nullable: false),
                    EmailQueuedCount = table.Column<int>(type: "int", nullable: false),
                    EmailSuppressedCount = table.Column<int>(type: "int", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    CreatedByDisplayName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    UpdatedByUserId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    UpdatedByDisplayName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    PublishedByUserId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    PublishedByDisplayName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformAnnouncements", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LegalDocumentVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LegalDocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Category = table.Column<int>(type: "int", nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    TitleEn = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    TitleAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    HtmlEn = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    HtmlAr = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    RevisionType = table.Column<int>(type: "int", nullable: false),
                    RequiresRenewedAcceptance = table.Column<bool>(type: "bit", nullable: false),
                    EffectiveAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PublishedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PublishedByUserId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    PublishedByDisplayName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Summary = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LegalDocumentVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LegalDocumentVersions_LegalDocuments_LegalDocumentId",
                        column: x => x.LegalDocumentId,
                        principalTable: "LegalDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PlatformAnnouncementDeliveries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AnnouncementId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecipientUserId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Channel = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformAnnouncementDeliveries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlatformAnnouncementDeliveries_PlatformAnnouncements_AnnouncementId",
                        column: x => x.AnnouncementId,
                        principalTable: "PlatformAnnouncements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LegalDocumentAcceptances_Category_VersionNumber",
                table: "LegalDocumentAcceptances",
                columns: new[] { "Category", "VersionNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_LegalDocumentAcceptances_UserId_LegalDocumentVersionId",
                table: "LegalDocumentAcceptances",
                columns: new[] { "UserId", "LegalDocumentVersionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LegalDocuments_Category",
                table: "LegalDocuments",
                column: "Category",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LegalDocumentVersions_Category_VersionNumber",
                table: "LegalDocumentVersions",
                columns: new[] { "Category", "VersionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LegalDocumentVersions_LegalDocumentId",
                table: "LegalDocumentVersions",
                column: "LegalDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_MobileAppReleasePolicies_Platform_CreatedAtUtc",
                table: "MobileAppReleasePolicies",
                columns: new[] { "Platform", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_MobileAppReleasePolicies_Platform_Status_ScheduledAtUtc",
                table: "MobileAppReleasePolicies",
                columns: new[] { "Platform", "Status", "ScheduledAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformAnnouncementDeliveries_AnnouncementId_RecipientUserId_Channel",
                table: "PlatformAnnouncementDeliveries",
                columns: new[] { "AnnouncementId", "RecipientUserId", "Channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlatformAnnouncements_CreatedAtUtc",
                table: "PlatformAnnouncements",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformAnnouncements_Status_ScheduledAtUtc",
                table: "PlatformAnnouncements",
                columns: new[] { "Status", "ScheduledAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LegalDocumentAcceptances");

            migrationBuilder.DropTable(
                name: "LegalDocumentVersions");

            migrationBuilder.DropTable(
                name: "MobileAppReleasePolicies");

            migrationBuilder.DropTable(
                name: "PlatformAnnouncementDeliveries");

            migrationBuilder.DropTable(
                name: "LegalDocuments");

            migrationBuilder.DropTable(
                name: "PlatformAnnouncements");
        }
    }
}
