using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.DB.Migrations
{
    /// <inheritdoc />
    public partial class AddDisputeReversalAccountingBatch02Round03Phase11 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "OverlappingAmount",
                table: "PaymentDisputes",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OverlappingDisputeId",
                table: "PaymentDisputes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OverlappingRefundId",
                table: "PaymentDisputes",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReversalAccountingMode",
                table: "PaymentDisputes",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Unclassified");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PaymentDisputes_ValidOverlappingAmount",
                table: "PaymentDisputes",
                sql: "[OverlappingAmount] IS NULL OR ([OverlappingAmount] > 0 AND [OverlappingAmount] <= [DisputedAmount])");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_PaymentDisputes_ValidOverlappingAmount",
                table: "PaymentDisputes");

            migrationBuilder.DropColumn(
                name: "OverlappingAmount",
                table: "PaymentDisputes");

            migrationBuilder.DropColumn(
                name: "OverlappingDisputeId",
                table: "PaymentDisputes");

            migrationBuilder.DropColumn(
                name: "OverlappingRefundId",
                table: "PaymentDisputes");

            migrationBuilder.DropColumn(
                name: "ReversalAccountingMode",
                table: "PaymentDisputes");
        }
    }
}
