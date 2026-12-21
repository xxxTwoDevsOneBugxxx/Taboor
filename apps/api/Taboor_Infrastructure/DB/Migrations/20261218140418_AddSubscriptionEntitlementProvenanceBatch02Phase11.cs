using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.DB.Migrations
{
    /// <inheritdoc />
    public partial class AddSubscriptionEntitlementProvenanceBatch02Phase11 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "EntitlementId",
                table: "TenantSubscriptionTermHistories",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CurrentEntitlementId",
                table: "TenantSubscriptions",
                type: "uniqueidentifier",
                nullable: false,
                defaultValueSql: "NEWID()");

            migrationBuilder.AddColumn<Guid>(
                name: "FundedEntitlementId",
                table: "BillingInvoices",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_BillingInvoices_TenantSubscriptionId_FundedEntitlementId",
                table: "BillingInvoices",
                columns: new[] { "TenantSubscriptionId", "FundedEntitlementId" },
                filter: "[FundedEntitlementId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_BillingInvoices_TenantSubscriptionId_FundedEntitlementId",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "EntitlementId",
                table: "TenantSubscriptionTermHistories");

            migrationBuilder.DropColumn(
                name: "CurrentEntitlementId",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "FundedEntitlementId",
                table: "BillingInvoices");
        }
    }
}
