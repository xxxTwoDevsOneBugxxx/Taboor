using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPlanPricingAndSubscriptionSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "AgreedPrice",
                table: "TenantSubscriptions",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "BillingCycle",
                table: "TenantSubscriptions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ConcurrencyStamp",
                table: "TenantSubscriptions",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "TenantSubscriptions",
                type: "nvarchar(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "EGP");

            migrationBuilder.AddColumn<int>(
                name: "MaxBranches",
                table: "TenantSubscriptions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxCounters",
                table: "TenantSubscriptions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxCountersPerBranch",
                table: "TenantSubscriptions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxMonthlyAppointments",
                table: "TenantSubscriptions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxMonthlyTickets",
                table: "TenantSubscriptions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxServices",
                table: "TenantSubscriptions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxServicesPerBranch",
                table: "TenantSubscriptions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxStaff",
                table: "TenantSubscriptions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxStaffPerBranch",
                table: "TenantSubscriptions",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PlanPriceId",
                table: "TenantSubscriptions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "TermsCapturedAt",
                table: "TenantSubscriptions",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AlterColumn<int>(
                name: "MaxServicesPerBranch",
                table: "Plans",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AlterColumn<int>(
                name: "MaxServices",
                table: "Plans",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AlterColumn<int>(
                name: "MaxBranches",
                table: "Plans",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<string>(
                name: "ConcurrencyStamp",
                table: "Plans",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "MaxCounters",
                table: "Plans",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxCountersPerBranch",
                table: "Plans",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxMonthlyAppointments",
                table: "Plans",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxMonthlyTickets",
                table: "Plans",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxStaff",
                table: "Plans",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxStaffPerBranch",
                table: "Plans",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PlanPrices",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlanId = table.Column<int>(type: "int", nullable: false),
                    BillingCycle = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false, defaultValue: "EGP"),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanPrices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlanPrices_Plans_PlanId",
                        column: x => x.PlanId,
                        principalTable: "Plans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TenantSubscriptionTermHistories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantSubscriptionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlanId = table.Column<int>(type: "int", nullable: false),
                    PlanPriceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AgreedPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false, defaultValue: "EGP"),
                    BillingCycle = table.Column<int>(type: "int", nullable: false),
                    MaxBranches = table.Column<int>(type: "int", nullable: true),
                    MaxStaff = table.Column<int>(type: "int", nullable: true),
                    MaxStaffPerBranch = table.Column<int>(type: "int", nullable: true),
                    MaxServices = table.Column<int>(type: "int", nullable: true),
                    MaxServicesPerBranch = table.Column<int>(type: "int", nullable: true),
                    MaxCounters = table.Column<int>(type: "int", nullable: true),
                    MaxCountersPerBranch = table.Column<int>(type: "int", nullable: true),
                    MaxMonthlyTickets = table.Column<int>(type: "int", nullable: true),
                    MaxMonthlyAppointments = table.Column<int>(type: "int", nullable: true),
                    PeriodStartDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    PeriodEndDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    TermsCapturedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SupersededAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ChangeType = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ActorUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantSubscriptionTermHistories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TenantSubscriptionTermHistories_TenantSubscriptions_TenantSubscriptionId",
                        column: x => x.TenantSubscriptionId,
                        principalTable: "TenantSubscriptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TenantSubscriptions_PlanPriceId",
                table: "TenantSubscriptions",
                column: "PlanPriceId");

            migrationBuilder.CreateIndex(
                name: "IX_PlanPrices_PlanId_BillingCycle_Currency",
                table: "PlanPrices",
                columns: new[] { "PlanId", "BillingCycle", "Currency" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TenantSubscriptionTermHistories_PlanId",
                table: "TenantSubscriptionTermHistories",
                column: "PlanId");

            migrationBuilder.CreateIndex(
                name: "IX_TenantSubscriptionTermHistories_TenantId",
                table: "TenantSubscriptionTermHistories",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_TenantSubscriptionTermHistories_TenantSubscriptionId",
                table: "TenantSubscriptionTermHistories",
                column: "TenantSubscriptionId");

            migrationBuilder.AddForeignKey(
                name: "FK_TenantSubscriptions_PlanPrices_PlanPriceId",
                table: "TenantSubscriptions",
                column: "PlanPriceId",
                principalTable: "PlanPrices",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Backfill ConcurrencyStamp on existing Plans
            migrationBuilder.Sql(@"
                UPDATE [Plans]
                SET [ConcurrencyStamp] = LOWER(REPLACE(CONVERT(nvarchar(36), NEWID()), '-', ''))
                WHERE [ConcurrencyStamp] = '' OR [ConcurrencyStamp] IS NULL;
            ");

            // Migrate each existing Plan's Price + BillingCycle into PlanPrices without inventing missing cycles
            migrationBuilder.Sql(@"
                INSERT INTO [PlanPrices] ([Id], [PlanId], [BillingCycle], [Amount], [Currency], [IsActive], [CreatedAt], [UpdatedAt], [ConcurrencyStamp])
                SELECT
                    NEWID(),
                    [Id],
                    [BillingCycle],
                    [Price],
                    'EGP',
                    [IsActive],
                    [CreatedAt],
                    [UpdatedAt],
                    LOWER(REPLACE(CONVERT(nvarchar(36), NEWID()), '-', ''))
                FROM [Plans];
            ");

            // Backfill TenantSubscriptions commercial snapshots from currently stored Plan terms;
            // newly introduced limits (MaxStaff*, MaxCounters*, MaxMonthly*) remain NULL (unlimited) so existing tenants are not unexpectedly restricted.
            migrationBuilder.Sql(@"
                UPDATE ts
                SET
                    ts.[PlanPriceId] = pp.[Id],
                    ts.[AgreedPrice] = p.[Price],
                    ts.[Currency] = 'EGP',
                    ts.[BillingCycle] = p.[BillingCycle],
                    ts.[MaxBranches] = p.[MaxBranches],
                    ts.[MaxServices] = p.[MaxServices],
                    ts.[MaxServicesPerBranch] = p.[MaxServicesPerBranch],
                    ts.[TermsCapturedAt] = ts.[CreatedAt],
                    ts.[ConcurrencyStamp] = LOWER(REPLACE(CONVERT(nvarchar(36), NEWID()), '-', ''))
                FROM [TenantSubscriptions] ts
                INNER JOIN [Plans] p ON ts.[PlanId] = p.[Id]
                INNER JOIN [PlanPrices] pp ON pp.[PlanId] = p.[Id] AND pp.[BillingCycle] = p.[BillingCycle] AND pp.[Currency] = 'EGP';
            ");

            migrationBuilder.DropColumn(
                name: "BillingCycle",
                table: "Plans");

            migrationBuilder.DropColumn(
                name: "Price",
                table: "Plans");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_TenantSubscriptions_PlanPrices_PlanPriceId",
                table: "TenantSubscriptions");

            migrationBuilder.DropTable(
                name: "PlanPrices");

            migrationBuilder.DropTable(
                name: "TenantSubscriptionTermHistories");

            migrationBuilder.DropIndex(
                name: "IX_TenantSubscriptions_PlanPriceId",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "AgreedPrice",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "BillingCycle",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "ConcurrencyStamp",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "MaxBranches",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "MaxCounters",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "MaxCountersPerBranch",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "MaxMonthlyAppointments",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "MaxMonthlyTickets",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "MaxServices",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "MaxServicesPerBranch",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "MaxStaff",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "MaxStaffPerBranch",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "PlanPriceId",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "TermsCapturedAt",
                table: "TenantSubscriptions");

            migrationBuilder.DropColumn(
                name: "ConcurrencyStamp",
                table: "Plans");

            migrationBuilder.DropColumn(
                name: "MaxCounters",
                table: "Plans");

            migrationBuilder.DropColumn(
                name: "MaxCountersPerBranch",
                table: "Plans");

            migrationBuilder.DropColumn(
                name: "MaxMonthlyAppointments",
                table: "Plans");

            migrationBuilder.DropColumn(
                name: "MaxMonthlyTickets",
                table: "Plans");

            migrationBuilder.DropColumn(
                name: "MaxStaff",
                table: "Plans");

            migrationBuilder.DropColumn(
                name: "MaxStaffPerBranch",
                table: "Plans");

            migrationBuilder.AlterColumn<int>(
                name: "MaxServicesPerBranch",
                table: "Plans",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "MaxServices",
                table: "Plans",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "MaxBranches",
                table: "Plans",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AddColumn<int>(
                name: "BillingCycle",
                table: "Plans",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "Price",
                table: "Plans",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);
        }
    }
}
