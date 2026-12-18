using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.DB.Migrations
{
    /// <inheritdoc />
    public partial class AddEvidenceSourceCheckConstraintsBatch02Round05Phase11 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_PaymentDisputes_ValidAccountingEvidenceSource",
                table: "PaymentDisputes",
                sql: "[AccountingEvidenceSource] IN ('None', 'ProviderSettlementReport', 'BankChargebackNotice', 'AcquirerLedgerReference')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PaymentDisputeAccountingHistories_ValidEvidenceSource",
                table: "PaymentDisputeAccountingHistories",
                sql: "[EvidenceSource] IN ('ProviderSettlementReport', 'BankChargebackNotice', 'AcquirerLedgerReference')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PaymentDisputes_ValidAccountingEvidenceSource",
                table: "PaymentDisputes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PaymentDisputeAccountingHistories_ValidEvidenceSource",
                table: "PaymentDisputeAccountingHistories");
        }
    }
}
