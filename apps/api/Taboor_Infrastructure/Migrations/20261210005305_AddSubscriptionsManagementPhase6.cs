using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSubscriptionsManagementPhase6 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PlanNameSnapshot",
                table: "TenantSubscriptionTermHistories",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "TenantSubscriptionTermHistories",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "CancelAtPeriodEnd",
                table: "TenantSubscriptions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "PlanNameSnapshot",
                table: "TenantSubscriptions",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "ScheduledCancellationEffectiveAt",
                table: "TenantSubscriptions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ScheduledCancellationReason",
                table: "TenantSubscriptions",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ScheduledCancellationRequestedAt",
                table: "TenantSubscriptions",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ScheduledCancellationRequestedByUserId",
                table: "TenantSubscriptions",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "WasTrial",
                table: "TenantSubscriptions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_TenantSubscriptionTermHistories_TenantId_SupersededAt",
                table: "TenantSubscriptionTermHistories",
                columns: new[] { "TenantId", "SupersededAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TenantSubscriptionTermHistories_TenantSubscriptionId_SupersededAt",
                table: "TenantSubscriptionTermHistories",
                columns: new[] { "TenantSubscriptionId", "SupersededAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TenantSubscriptions_CancelAtPeriodEnd_ScheduledCancellationEffectiveAt",
                table: "TenantSubscriptions",
                columns: new[] { "CancelAtPeriodEnd", "ScheduledCancellationEffectiveAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TenantSubscriptions_Status_EndDate",
                table: "TenantSubscriptions",
                columns: new[] { "Status", "EndDate" });

            migrationBuilder.CreateIndex(
                name: "IX_TenantSubscriptions_Status_TrialEndsAt",
                table: "TenantSubscriptions",
                columns: new[] { "Status", "TrialEndsAt" });

            migrationBuilder.Sql(@"
                UPDATE s
                SET s.PlanNameSnapshot = p.Name
                FROM TenantSubscriptions s
                INNER JOIN Plans p ON p.Id = s.PlanId
                WHERE s.PlanNameSnapshot = N'';

                UPDATE h
                SET h.PlanNameSnapshot = p.Name
                FROM TenantSubscriptionTermHistories h
                INNER JOIN Plans p ON p.Id = h.PlanId
                WHERE h.PlanNameSnapshot IS NULL;

                UPDATE TenantSubscriptions
                SET WasTrial = 1
                WHERE Status = N'Trialing' OR TrialEndsAt IS NOT NULL;
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TenantSubscriptionTermHistories_TenantId_SupersededAt",
                table: "TenantSubscriptionTermHistories");

            migrationBuilder.DropIndex(
                name: "IX_TenantSubscriptionTermHistories_TenantSubscriptionId_SupersededAt",
                table: "TenantSubscriptionTermHistories");

            migrationBuilder.DropIndex(
                name: "IX_TenantSubscriptions_CancelAtPeriodEnd_ScheduledCancellationEffectiveAt",
                table: "TenantSubscriptions");

            migrationBuilder.DropIndex(
                name: "IX_TenantSubscriptions_Status_EndDate",
                table: "TenantSubscriptions");

            migrationBuilder.DropIndex(
                name: "IX_TenantSubscriptions_Status_TrialEndsAt",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "PlanNameSnapshot",
                table: "TenantSubscriptionTermHistories");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "TenantSubscriptionTermHistories");

            migrationBuilder.DropColumn(
                name: "CancelAtPeriodEnd",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "PlanNameSnapshot",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "ScheduledCancellationEffectiveAt",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "ScheduledCancellationReason",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "ScheduledCancellationRequestedAt",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "ScheduledCancellationRequestedByUserId",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "WasTrial",
                table: "TenantSubscriptions");
        }
    }
}
