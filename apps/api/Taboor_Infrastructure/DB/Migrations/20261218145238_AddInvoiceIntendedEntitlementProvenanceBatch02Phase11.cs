using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.DB.Migrations
{
    /// <inheritdoc />
    public partial class AddInvoiceIntendedEntitlementProvenanceBatch02Phase11 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "IntendedBaseEntitlementId",
                table: "BillingInvoices",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_BillingInvoices_TenantSubscriptionId_IntendedBaseEntitlementId",
                table: "BillingInvoices",
                columns: new[] { "TenantSubscriptionId", "IntendedBaseEntitlementId" },
                filter: "[IntendedBaseEntitlementId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_BillingInvoices_TenantSubscriptionId_IntendedBaseEntitlementId",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "IntendedBaseEntitlementId",
                table: "BillingInvoices");
        }
    }
}
