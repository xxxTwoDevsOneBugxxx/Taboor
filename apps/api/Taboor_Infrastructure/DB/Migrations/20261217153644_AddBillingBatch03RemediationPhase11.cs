using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.DB.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingBatch03RemediationPhase11 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                table: "TenantAccountCreditLedgerEntries",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestFingerprint",
                table: "TenantAccountCreditLedgerEntries",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_TenantAccountCreditLedger_Balance_IdempotencyKey",
                table: "TenantAccountCreditLedgerEntries",
                columns: new[] { "AccountCreditBalanceId", "IdempotencyKey" },
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_TenantAccountCreditLedger_Balance_IdempotencyKey",
                table: "TenantAccountCreditLedgerEntries");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                table: "TenantAccountCreditLedgerEntries");

            migrationBuilder.DropColumn(
                name: "RequestFingerprint",
                table: "TenantAccountCreditLedgerEntries");
        }
    }
}
