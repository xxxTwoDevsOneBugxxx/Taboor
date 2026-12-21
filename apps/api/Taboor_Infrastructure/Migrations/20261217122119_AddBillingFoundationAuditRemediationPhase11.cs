using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingFoundationAuditRemediationPhase11 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SystemCacheVersions",
                columns: table => new
                {
                    CacheKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SystemCacheVersions", x => x.CacheKey);
                    table.CheckConstraint("CK_SystemCacheVersions_PositiveVersion", "[Version] >= 1");
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_BillingPaymentAttempts_PositiveAmount",
                table: "BillingPaymentAttempts",
                sql: "[Amount] > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SystemCacheVersions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BillingPaymentAttempts_PositiveAmount",
                table: "BillingPaymentAttempts");
        }
    }
}
