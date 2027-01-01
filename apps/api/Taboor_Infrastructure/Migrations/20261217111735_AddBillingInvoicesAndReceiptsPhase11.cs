using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingInvoicesAndReceiptsPhase11 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IssuerAddressArSnapshot",
                table: "BillingReceipts",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerAddressEnSnapshot",
                table: "BillingReceipts",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerCommercialRegSnapshot",
                table: "BillingReceipts",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerEmailSnapshot",
                table: "BillingReceipts",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerNameArSnapshot",
                table: "BillingReceipts",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerNameEnSnapshot",
                table: "BillingReceipts",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerPhoneSnapshot",
                table: "BillingReceipts",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerTaxRegSnapshot",
                table: "BillingReceipts",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PaymentDateUtc",
                table: "BillingReceipts",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<string>(
                name: "PaymentMethodSnapshot",
                table: "BillingReceipts",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "PaymentReferenceSnapshot",
                table: "BillingReceipts",
                type: "nvarchar(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TenantNameSnapshot",
                table: "BillingReceipts",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                table: "BillingInvoices",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "InternalNotes",
                table: "BillingInvoices",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuedByUserId",
                table: "BillingInvoices",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerAddressArSnapshot",
                table: "BillingInvoices",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerAddressEnSnapshot",
                table: "BillingInvoices",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerCommercialRegSnapshot",
                table: "BillingInvoices",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerEmailSnapshot",
                table: "BillingInvoices",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerNameArSnapshot",
                table: "BillingInvoices",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerNameEnSnapshot",
                table: "BillingInvoices",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerPhoneSnapshot",
                table: "BillingInvoices",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerTaxRegSnapshot",
                table: "BillingInvoices",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PaymentTermsDaysSnapshot",
                table: "BillingInvoices",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Purpose",
                table: "BillingInvoices",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "RequestFingerprint",
                table: "BillingInvoices",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SettingsVersionSnapshot",
                table: "BillingInvoices",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "TaxableAmount",
                table: "BillingInvoices",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "TenantAddressSnapshot",
                table: "BillingInvoices",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TenantEmailSnapshot",
                table: "BillingInvoices",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TenantPhoneSnapshot",
                table: "BillingInvoices",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VoidedByUserId",
                table: "BillingInvoices",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerAddressArSnapshot",
                table: "BillingCreditNotes",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerAddressEnSnapshot",
                table: "BillingCreditNotes",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerCommercialRegSnapshot",
                table: "BillingCreditNotes",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerNameArSnapshot",
                table: "BillingCreditNotes",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerNameEnSnapshot",
                table: "BillingCreditNotes",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IssuerTaxRegSnapshot",
                table: "BillingCreditNotes",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OriginalInvoiceNumberSnapshot",
                table: "BillingCreditNotes",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TenantNameSnapshot",
                table: "BillingCreditNotes",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "BillingDocumentSequences",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Environment = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Year = table.Column<int>(type: "int", nullable: false),
                    LastNumber = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BillingDocumentSequences", x => x.Id);
                    table.CheckConstraint("CK_BillingDocumentSequences_NonNegative", "[LastNumber] >= 0");
                });

            migrationBuilder.CreateIndex(
                name: "UX_BillingReceipts_Invoice_Payment",
                table: "BillingReceipts",
                columns: new[] { "InvoiceId", "PaymentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_BillingInvoices_Tenant_IdempotencyKey",
                table: "BillingInvoices",
                columns: new[] { "TenantId", "IdempotencyKey" },
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_BillingCreditNotes_Invoice_Refund",
                table: "BillingCreditNotes",
                columns: new[] { "InvoiceId", "RefundId" },
                unique: true,
                filter: "[RefundId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_BillingDocumentSequences_Type_Env_Year",
                table: "BillingDocumentSequences",
                columns: new[] { "DocumentType", "Environment", "Year" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BillingDocumentSequences");

            migrationBuilder.DropIndex(
                name: "UX_BillingReceipts_Invoice_Payment",
                table: "BillingReceipts");

            migrationBuilder.DropIndex(
                name: "UX_BillingInvoices_Tenant_IdempotencyKey",
                table: "BillingInvoices");

            migrationBuilder.DropIndex(
                name: "UX_BillingCreditNotes_Invoice_Refund",
                table: "BillingCreditNotes");

            migrationBuilder.DropColumn(
                name: "IssuerAddressArSnapshot",
                table: "BillingReceipts");

            migrationBuilder.DropColumn(
                name: "IssuerAddressEnSnapshot",
                table: "BillingReceipts");

            migrationBuilder.DropColumn(
                name: "IssuerCommercialRegSnapshot",
                table: "BillingReceipts");

            migrationBuilder.DropColumn(
                name: "IssuerEmailSnapshot",
                table: "BillingReceipts");

            migrationBuilder.DropColumn(
                name: "IssuerNameArSnapshot",
                table: "BillingReceipts");

            migrationBuilder.DropColumn(
                name: "IssuerNameEnSnapshot",
                table: "BillingReceipts");

            migrationBuilder.DropColumn(
                name: "IssuerPhoneSnapshot",
                table: "BillingReceipts");

            migrationBuilder.DropColumn(
                name: "IssuerTaxRegSnapshot",
                table: "BillingReceipts");

            migrationBuilder.DropColumn(
                name: "PaymentDateUtc",
                table: "BillingReceipts");

            migrationBuilder.DropColumn(
                name: "PaymentMethodSnapshot",
                table: "BillingReceipts");

            migrationBuilder.DropColumn(
                name: "PaymentReferenceSnapshot",
                table: "BillingReceipts");

            migrationBuilder.DropColumn(
                name: "TenantNameSnapshot",
                table: "BillingReceipts");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "InternalNotes",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "IssuedByUserId",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "IssuerAddressArSnapshot",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "IssuerAddressEnSnapshot",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "IssuerCommercialRegSnapshot",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "IssuerEmailSnapshot",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "IssuerNameArSnapshot",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "IssuerNameEnSnapshot",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "IssuerPhoneSnapshot",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "IssuerTaxRegSnapshot",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "PaymentTermsDaysSnapshot",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "Purpose",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "RequestFingerprint",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "SettingsVersionSnapshot",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "TaxableAmount",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "TenantAddressSnapshot",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "TenantEmailSnapshot",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "TenantPhoneSnapshot",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "VoidedByUserId",
                table: "BillingInvoices");

            migrationBuilder.DropColumn(
                name: "IssuerAddressArSnapshot",
                table: "BillingCreditNotes");

            migrationBuilder.DropColumn(
                name: "IssuerAddressEnSnapshot",
                table: "BillingCreditNotes");

            migrationBuilder.DropColumn(
                name: "IssuerCommercialRegSnapshot",
                table: "BillingCreditNotes");

            migrationBuilder.DropColumn(
                name: "IssuerNameArSnapshot",
                table: "BillingCreditNotes");

            migrationBuilder.DropColumn(
                name: "IssuerNameEnSnapshot",
                table: "BillingCreditNotes");

            migrationBuilder.DropColumn(
                name: "IssuerTaxRegSnapshot",
                table: "BillingCreditNotes");

            migrationBuilder.DropColumn(
                name: "OriginalInvoiceNumberSnapshot",
                table: "BillingCreditNotes");

            migrationBuilder.DropColumn(
                name: "TenantNameSnapshot",
                table: "BillingCreditNotes");
        }
    }
}
