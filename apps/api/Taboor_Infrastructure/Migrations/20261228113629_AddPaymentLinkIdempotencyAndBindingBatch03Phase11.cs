using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPaymentLinkIdempotencyAndBindingBatch03Phase11 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OnlinePaymentLinks_TenantId",
                table: "OnlinePaymentLinks");

            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                table: "OnlinePaymentLinks",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestFingerprint",
                table: "OnlinePaymentLinks",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestFingerprint",
                table: "BillingPayments",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_OnlinePaymentLinks_Invoice_Status",
                table: "OnlinePaymentLinks",
                columns: new[] { "InvoiceId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_OnlinePaymentLinks_RelatedPaymentId",
                table: "OnlinePaymentLinks",
                column: "RelatedPaymentId",
                filter: "[RelatedPaymentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_OnlinePaymentLinks_Tenant_Env_IdempotencyKey",
                table: "OnlinePaymentLinks",
                columns: new[] { "TenantId", "Environment", "IdempotencyKey" },
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OnlinePaymentLinks_Invoice_Status",
                table: "OnlinePaymentLinks");

            migrationBuilder.DropIndex(
                name: "IX_OnlinePaymentLinks_RelatedPaymentId",
                table: "OnlinePaymentLinks");

            migrationBuilder.DropIndex(
                name: "UX_OnlinePaymentLinks_Tenant_Env_IdempotencyKey",
                table: "OnlinePaymentLinks");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                table: "OnlinePaymentLinks");

            migrationBuilder.DropColumn(
                name: "RequestFingerprint",
                table: "OnlinePaymentLinks");

            migrationBuilder.DropColumn(
                name: "RequestFingerprint",
                table: "BillingPayments");

            migrationBuilder.CreateIndex(
                name: "IX_OnlinePaymentLinks_TenantId",
                table: "OnlinePaymentLinks",
                column: "TenantId");
        }
    }
}
