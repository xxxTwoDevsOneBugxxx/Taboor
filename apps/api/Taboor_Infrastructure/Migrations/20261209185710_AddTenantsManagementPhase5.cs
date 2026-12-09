using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTenantsManagementPhase5 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BranchServices_Branches_BranchId",
                table: "BranchServices");

            migrationBuilder.DropForeignKey(
                name: "FK_BranchServices_Services_ServiceId",
                table: "BranchServices");

            migrationBuilder.DropIndex(
                name: "IX_TenantSubscriptions_TenantId",
                table: "TenantSubscriptions");

            migrationBuilder.AddColumn<string>(
                name: "InvitedTenantRole",
                table: "UserInvitations",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "UserInvitations",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "Tenants",
                type: "nvarchar(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Unspecified");

            migrationBuilder.AddColumn<string>(
                name: "ConcurrencyStamp",
                table: "Tenants",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "CountryCode",
                table: "Tenants",
                type: "nvarchar(2)",
                maxLength: 2,
                nullable: false,
                defaultValue: "EG");

            migrationBuilder.AddColumn<string>(
                name: "CreationSource",
                table: "Tenants",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Unknown");

            migrationBuilder.AddColumn<string>(
                name: "Currency",
                table: "Tenants",
                type: "nvarchar(3)",
                maxLength: 3,
                nullable: false,
                defaultValue: "EGP");

            migrationBuilder.AddColumn<string>(
                name: "DefaultLanguage",
                table: "Tenants",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "ar");

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAt",
                table: "Tenants",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeletedByUserId",
                table: "Tenants",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeletionReason",
                table: "Tenants",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "Tenants",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HeadquartersAddress",
                table: "Tenants",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDeleted",
                table: "Tenants",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "PreviousStatusBeforeDelete",
                table: "Tenants",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SuspendedAt",
                table: "Tenants",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SuspendedByUserId",
                table: "Tenants",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SuspensionReason",
                table: "Tenants",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TimeZone",
                table: "Tenants",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "Africa/Cairo");

            migrationBuilder.AddColumn<string>(
                name: "WebsiteUrl",
                table: "Tenants",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TenantId",
                table: "BranchServices",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.Sql("""
                UPDATE [Tenants]
                SET [ConcurrencyStamp] = LOWER(REPLACE(CAST(NEWID() AS NVARCHAR(36)), '-', ''))
                WHERE [ConcurrencyStamp] = '';

                IF EXISTS (
                    SELECT 1
                    FROM [BranchServices] AS [bs]
                    INNER JOIN [Branches] AS [b] ON [b].[Id] = [bs].[BranchId]
                    INNER JOIN [Services] AS [s] ON [s].[Id] = [bs].[ServiceId]
                    WHERE [b].[TenantId] <> [s].[TenantId]
                )
                BEGIN
                    THROW 50001, 'Cross-tenant BranchServices rows detected during migration. Resolve mismatched branch/service tenant links manually before applying composite tenant foreign keys.', 1;
                END;

                UPDATE [bs]
                SET [bs].[TenantId] = [b].[TenantId]
                FROM [BranchServices] AS [bs]
                INNER JOIN [Branches] AS [b] ON [b].[Id] = [bs].[BranchId];
                """);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Services_Id_TenantId",
                table: "Services",
                columns: new[] { "Id", "TenantId" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Branches_Id_TenantId",
                table: "Branches",
                columns: new[] { "Id", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_UserInvitations_TenantId_Status",
                table: "UserInvitations",
                columns: new[] { "TenantId", "Status" });

            migrationBuilder.CreateIndex(
                name: "UX_TenantSubscriptions_Tenant_ActiveOrTrialing",
                table: "TenantSubscriptions",
                column: "TenantId",
                unique: true,
                filter: "[Status] IN ('Active', 'Trialing')");

            migrationBuilder.CreateIndex(
                name: "IX_Tenants_IsDeleted_Category",
                table: "Tenants",
                columns: new[] { "IsDeleted", "Category" });

            migrationBuilder.CreateIndex(
                name: "IX_Tenants_IsDeleted_Status",
                table: "Tenants",
                columns: new[] { "IsDeleted", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_BranchServices_BranchId_TenantId",
                table: "BranchServices",
                columns: new[] { "BranchId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_BranchServices_ServiceId_TenantId",
                table: "BranchServices",
                columns: new[] { "ServiceId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_BranchServices_TenantId_BranchId_IsActive",
                table: "BranchServices",
                columns: new[] { "TenantId", "BranchId", "IsActive" });

            migrationBuilder.AddForeignKey(
                name: "FK_BranchServices_Branches_BranchId_TenantId",
                table: "BranchServices",
                columns: new[] { "BranchId", "TenantId" },
                principalTable: "Branches",
                principalColumns: new[] { "Id", "TenantId" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_BranchServices_Services_ServiceId_TenantId",
                table: "BranchServices",
                columns: new[] { "ServiceId", "TenantId" },
                principalTable: "Services",
                principalColumns: new[] { "Id", "TenantId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BranchServices_Branches_BranchId_TenantId",
                table: "BranchServices");

            migrationBuilder.DropForeignKey(
                name: "FK_BranchServices_Services_ServiceId_TenantId",
                table: "BranchServices");

            migrationBuilder.DropIndex(
                name: "IX_UserInvitations_TenantId_Status",
                table: "UserInvitations");

            migrationBuilder.DropIndex(
                name: "UX_TenantSubscriptions_Tenant_ActiveOrTrialing",
                table: "TenantSubscriptions");

            migrationBuilder.DropIndex(
                name: "IX_Tenants_IsDeleted_Category",
                table: "Tenants");

            migrationBuilder.DropIndex(
                name: "IX_Tenants_IsDeleted_Status",
                table: "Tenants");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Services_Id_TenantId",
                table: "Services");

            migrationBuilder.DropIndex(
                name: "IX_BranchServices_BranchId_TenantId",
                table: "BranchServices");

            migrationBuilder.DropIndex(
                name: "IX_BranchServices_ServiceId_TenantId",
                table: "BranchServices");

            migrationBuilder.DropIndex(
                name: "IX_BranchServices_TenantId_BranchId_IsActive",
                table: "BranchServices");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Branches_Id_TenantId",
                table: "Branches");

            migrationBuilder.DropColumn(
                name: "InvitedTenantRole",
                table: "UserInvitations");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "UserInvitations");

            migrationBuilder.DropColumn(
                name: "Category",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "ConcurrencyStamp",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "CountryCode",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "CreationSource",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "Currency",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "DefaultLanguage",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "DeletedByUserId",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "DeletionReason",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "HeadquartersAddress",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "IsDeleted",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "PreviousStatusBeforeDelete",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "SuspendedAt",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "SuspendedByUserId",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "SuspensionReason",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "TimeZone",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "WebsiteUrl",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "TenantId",
                table: "BranchServices");

            migrationBuilder.CreateIndex(
                name: "IX_TenantSubscriptions_TenantId",
                table: "TenantSubscriptions",
                column: "TenantId");

            migrationBuilder.AddForeignKey(
                name: "FK_BranchServices_Branches_BranchId",
                table: "BranchServices",
                column: "BranchId",
                principalTable: "Branches",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_BranchServices_Services_ServiceId",
                table: "BranchServices",
                column: "ServiceId",
                principalTable: "Services",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
