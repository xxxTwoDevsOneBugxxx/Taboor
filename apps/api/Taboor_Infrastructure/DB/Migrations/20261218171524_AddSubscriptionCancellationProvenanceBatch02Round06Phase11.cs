using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.DB.Migrations
{
    /// <inheritdoc />
    public partial class AddSubscriptionCancellationProvenanceBatch02Round06Phase11 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CanceledEntitlementId",
                table: "TenantSubscriptions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CancellationInvoiceId",
                table: "TenantSubscriptions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancellationSource",
                table: "TenantSubscriptions",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Unknown");

            migrationBuilder.AddColumn<Guid>(
                name: "CancellationTriggerDisputeId",
                table: "TenantSubscriptions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CancellationTriggerPaymentId",
                table: "TenantSubscriptions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CancellationTriggerRefundId",
                table: "TenantSubscriptions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastFinancialTerminationAtUtc",
                table: "TenantSubscriptions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TenantSubscriptions_CancellationInvoiceId",
                table: "TenantSubscriptions",
                column: "CancellationInvoiceId",
                filter: "[CancellationInvoiceId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TenantSubscriptions_CancellationInvoiceId",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "CanceledEntitlementId",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "CancellationInvoiceId",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "CancellationSource",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "CancellationTriggerDisputeId",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "CancellationTriggerPaymentId",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "CancellationTriggerRefundId",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "LastFinancialTerminationAtUtc",
                table: "TenantSubscriptions");
        }
    }
}
