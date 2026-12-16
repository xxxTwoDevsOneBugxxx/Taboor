using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.DB.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingBatch01RefundIntegrityHardeningPhase11 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "UX_BillingCreditNotes_RefundId",
                table: "BillingCreditNotes",
                column: "RefundId",
                unique: true,
                filter: "[RefundId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_BillingCreditNotes_RefundId",
                table: "BillingCreditNotes");
        }
    }
}
