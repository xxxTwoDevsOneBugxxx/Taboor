using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.DB.Migrations
{
    /// <inheritdoc />
    public partial class AddDisputeAccountingEvidenceAndHistoryBatch02Round04Phase11 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AccountingClassifiedAtUtc",
                table: "PaymentDisputes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AccountingClassifiedByUserId",
                table: "PaymentDisputes",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AccountingEvidenceReference",
                table: "PaymentDisputes",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AccountingEvidenceSource",
                table: "PaymentDisputes",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<string>(
                name: "AccountingJustification",
                table: "PaymentDisputes",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PaymentDisputeAccountingHistories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DisputeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Environment = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    PreviousMode = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    NewMode = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    PreviousOverlappingRefundId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    NewOverlappingRefundId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PreviousOverlappingDisputeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    NewOverlappingDisputeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PreviousOverlappingAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    NewOverlappingAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    EvidenceSource = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    EvidenceReference = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Justification = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ActorUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    RecordedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EntitlementTerminatedAfterEvaluation = table.Column<bool>(type: "bit", nullable: false),
                    EntitlementEvaluationOutcome = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentDisputeAccountingHistories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PaymentDisputeAccountingHistories_PaymentDisputes_DisputeId",
                        column: x => x.DisputeId,
                        principalTable: "PaymentDisputes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PaymentDisputeAccountingHistories_Dispute_RecordedAt",
                table: "PaymentDisputeAccountingHistories",
                columns: new[] { "DisputeId", "RecordedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PaymentDisputeAccountingHistories");

            migrationBuilder.DropColumn(
                name: "AccountingClassifiedAtUtc",
                table: "PaymentDisputes");

            migrationBuilder.DropColumn(
                name: "AccountingClassifiedByUserId",
                table: "PaymentDisputes");

            migrationBuilder.DropColumn(
                name: "AccountingEvidenceReference",
                table: "PaymentDisputes");

            migrationBuilder.DropColumn(
                name: "AccountingEvidenceSource",
                table: "PaymentDisputes");

            migrationBuilder.DropColumn(
                name: "AccountingJustification",
                table: "PaymentDisputes");
        }
    }
}
