using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBillingSubscriptionLifecyclePhase11 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_TenantSubscriptions_Tenant_ActiveOrTrialing",
                table: "TenantSubscriptions");

            migrationBuilder.AddColumn<DateTime>(
                name: "GracePeriodEndsAtUtc",
                table: "TenantSubscriptions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastRenewalBilledPeriodEndUtc",
                table: "TenantSubscriptions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "LastRenewalInvoiceId",
                table: "TenantSubscriptions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SubscriptionBillingConsents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantSubscriptionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsConsented = table.Column<bool>(type: "bit", nullable: false),
                    ConsentedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ConsentedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ConsentSource = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    RevokedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RevokedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SubscriptionBillingConsents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SubscriptionBillingConsents_TenantSubscriptions_TenantSubscriptionId",
                        column: x => x.TenantSubscriptionId,
                        principalTable: "TenantSubscriptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SubscriptionBillingConsents_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "UX_TenantSubscriptions_Tenant_ActiveOrTrialing",
                table: "TenantSubscriptions",
                column: "TenantId",
                unique: true,
                filter: "[Status] IN ('Active', 'Trialing', 'PastDue')");

            migrationBuilder.CreateIndex(
                name: "IX_SubscriptionBillingConsents_TenantId",
                table: "SubscriptionBillingConsents",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "UX_SubscriptionBillingConsents_ActivePerSubscription",
                table: "SubscriptionBillingConsents",
                column: "TenantSubscriptionId",
                unique: true,
                filter: "[IsConsented] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SubscriptionBillingConsents");

            migrationBuilder.DropIndex(
                name: "UX_TenantSubscriptions_Tenant_ActiveOrTrialing",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "GracePeriodEndsAtUtc",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "LastRenewalBilledPeriodEndUtc",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "LastRenewalInvoiceId",
                table: "TenantSubscriptions");

            migrationBuilder.CreateIndex(
                name: "UX_TenantSubscriptions_Tenant_ActiveOrTrialing",
                table: "TenantSubscriptions",
                column: "TenantId",
                unique: true,
                filter: "[Status] IN ('Active', 'Trialing')");
        }
    }
}
