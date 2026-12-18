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
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'[dbo].[BillingCreditNotes]', N'U') IS NOT NULL
                   AND EXISTS (
                       SELECT 1
                       FROM [dbo].[BillingCreditNotes]
                       WHERE [RefundId] IS NOT NULL
                       GROUP BY [RefundId]
                       HAVING COUNT(*) > 1
                   )
                BEGIN
                    THROW 51001, 'Billing migration preflight blocked UX_BillingCreditNotes_RefundId: duplicate non-null RefundId records exist in BillingCreditNotes. Historical records preserved.', 1;
                END
                """);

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
