using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddEmailSettingsAndTemplatesPhase10 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "EmailDeliveryLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TemplateKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    EffectiveVersionNumber = table.Column<int>(type: "int", nullable: true),
                    IsDefaultTemplate = table.Column<bool>(type: "bit", nullable: false),
                    UsedFallback = table.Column<bool>(type: "bit", nullable: false),
                    FallbackReason = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Language = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    DeliveryPurpose = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    IsTest = table.Column<bool>(type: "bit", nullable: false),
                    RecipientEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    FailureCategory = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    SafeFailureSummary = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    CorrelationId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmailDeliveryLogs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EmailTemplates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TemplateKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ActiveVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActiveVersionNumber = table.Column<int>(type: "int", nullable: true),
                    ContractVersion = table.Column<int>(type: "int", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    UpdatedByDisplayName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmailTemplates", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EmailTemplateDrafts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmailTemplateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TemplateKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ContractVersion = table.Column<int>(type: "int", nullable: false),
                    SubjectEn = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    HtmlEn = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    VisualBlocksEnJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SubjectAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    HtmlAr = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    VisualBlocksArJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    UpdatedByDisplayName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmailTemplateDrafts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmailTemplateDrafts_EmailTemplates_EmailTemplateId",
                        column: x => x.EmailTemplateId,
                        principalTable: "EmailTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "EmailTemplateVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EmailTemplateId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TemplateKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    ContractVersion = table.Column<int>(type: "int", nullable: false),
                    SubjectEn = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    HtmlEn = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    VisualBlocksEnJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SubjectAr = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    HtmlAr = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    VisualBlocksArJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PublicationNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    PublishedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PublishedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    PublishedByDisplayName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmailTemplateVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmailTemplateVersions_EmailTemplates_EmailTemplateId",
                        column: x => x.EmailTemplateId,
                        principalTable: "EmailTemplates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_EmailDeliveryLogs_CreatedAtUtc",
                table: "EmailDeliveryLogs",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_EmailDeliveryLogs_Status_CreatedAtUtc",
                table: "EmailDeliveryLogs",
                columns: new[] { "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_EmailDeliveryLogs_TemplateKey_CreatedAtUtc",
                table: "EmailDeliveryLogs",
                columns: new[] { "TemplateKey", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_EmailTemplateDrafts_EmailTemplateId",
                table: "EmailTemplateDrafts",
                column: "EmailTemplateId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmailTemplateDrafts_TemplateKey",
                table: "EmailTemplateDrafts",
                column: "TemplateKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmailTemplates_TemplateKey",
                table: "EmailTemplates",
                column: "TemplateKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmailTemplateVersions_EmailTemplateId",
                table: "EmailTemplateVersions",
                column: "EmailTemplateId");

            migrationBuilder.CreateIndex(
                name: "IX_EmailTemplateVersions_TemplateKey_VersionNumber",
                table: "EmailTemplateVersions",
                columns: new[] { "TemplateKey", "VersionNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmailDeliveryLogs");

            migrationBuilder.DropTable(
                name: "EmailTemplateDrafts");

            migrationBuilder.DropTable(
                name: "EmailTemplateVersions");

            migrationBuilder.DropTable(
                name: "EmailTemplates");
        }
    }
}
