using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.DB.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingBatch01RemediationPhase11 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                table: "BillingRefunds",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestFingerprint",
                table: "BillingRefunds",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_BillingRefunds_Tenant_Env_IdempotencyKey",
                table: "BillingRefunds",
                columns: new[] { "TenantId", "Environment", "IdempotencyKey" },
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_BillingRefunds_Tenant_Env_IdempotencyKey",
                table: "BillingRefunds");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                table: "BillingRefunds");

            migrationBuilder.DropColumn(
                name: "RequestFingerprint",
                table: "BillingRefunds");
        }
    }
}
