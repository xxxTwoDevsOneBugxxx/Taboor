using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddFeatureFlagsAndEntitlementsPhase7 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FeatureConfigVersions",
                columns: table => new
                {
                    ScopeKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FeatureConfigVersions", x => x.ScopeKey);
                });

            migrationBuilder.CreateTable(
                name: "FeatureOverrides",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FeatureKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Scope = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    State = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    RestrictionMode = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    EffectiveFrom = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    RevokedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RevokedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    RevocationReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ExpiredProcessedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    UpdatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FeatureOverrides", x => x.Id);
                    table.CheckConstraint("CK_FeatureOverrides_Scope_BranchId", "([Scope] = 'Tenant' AND [BranchId] IS NULL) OR ([Scope] = 'Branch' AND [BranchId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_FeatureOverrides_Branches_BranchId_TenantId",
                        columns: x => new { x.BranchId, x.TenantId },
                        principalTable: "Branches",
                        principalColumns: new[] { "Id", "TenantId" });
                    table.ForeignKey(
                        name: "FK_FeatureOverrides_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "GlobalFeatureFlags",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FeatureKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsEnabled = table.Column<bool>(type: "bit", nullable: false),
                    RestrictionMode = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    EffectiveFrom = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ExpiredProcessedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GlobalFeatureFlags", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PlanFeatureEntitlements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlanId = table.Column<int>(type: "int", nullable: false),
                    FeatureKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanFeatureEntitlements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlanFeatureEntitlements_Plans_PlanId",
                        column: x => x.PlanId,
                        principalTable: "Plans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TenantSubscriptionFeatureEntitlements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantSubscriptionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FeatureKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsMigrationInitialized = table.Column<bool>(type: "bit", nullable: false),
                    CapturedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantSubscriptionFeatureEntitlements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TenantSubscriptionFeatureEntitlements_TenantSubscriptions_TenantSubscriptionId",
                        column: x => x.TenantSubscriptionId,
                        principalTable: "TenantSubscriptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TenantSubscriptionTermFeatureEntitlements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantSubscriptionTermHistoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FeatureKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsMigrationInitialized = table.Column<bool>(type: "bit", nullable: false),
                    CapturedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantSubscriptionTermFeatureEntitlements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TenantSubscriptionTermFeatureEntitlements_TenantSubscriptionTermHistories_TenantSubscriptionTermHistoryId",
                        column: x => x.TenantSubscriptionTermHistoryId,
                        principalTable: "TenantSubscriptionTermHistories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FeatureOverrides_Branch_Active",
                table: "FeatureOverrides",
                columns: new[] { "BranchId", "IsActive" },
                filter: "[BranchId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FeatureOverrides_BranchId_TenantId",
                table: "FeatureOverrides",
                columns: new[] { "BranchId", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_FeatureOverrides_Tenant_Active_ExpiresAt",
                table: "FeatureOverrides",
                columns: new[] { "TenantId", "IsActive", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "UX_FeatureOverrides_Active_Scope",
                table: "FeatureOverrides",
                columns: new[] { "FeatureKey", "Scope", "TenantId", "BranchId" },
                unique: true,
                filter: "[IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_GlobalFeatureFlags_ExpiresAt",
                table: "GlobalFeatureFlags",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "UX_GlobalFeatureFlags_FeatureKey",
                table: "GlobalFeatureFlags",
                column: "FeatureKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlanFeatureEntitlements_FeatureKey",
                table: "PlanFeatureEntitlements",
                column: "FeatureKey");

            migrationBuilder.CreateIndex(
                name: "UX_PlanFeatureEntitlements_PlanId_FeatureKey",
                table: "PlanFeatureEntitlements",
                columns: new[] { "PlanId", "FeatureKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TenantSubFeatureEntitlements_TenantId_FeatureKey",
                table: "TenantSubscriptionFeatureEntitlements",
                columns: new[] { "TenantId", "FeatureKey" });

            migrationBuilder.CreateIndex(
                name: "UX_TenantSubFeatureEntitlements_SubId_FeatureKey",
                table: "TenantSubscriptionFeatureEntitlements",
                columns: new[] { "TenantSubscriptionId", "FeatureKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_TenantSubTermFeatureEntitlements_TermId_FeatureKey",
                table: "TenantSubscriptionTermFeatureEntitlements",
                columns: new[] { "TenantSubscriptionTermHistoryId", "FeatureKey" },
                unique: true);

            // Conservative Phase 7 Backfill:
            // 1. Grant currently Available capabilities to existing Plans.
            // 2. Initialize TenantSubscriptionFeatureEntitlements (IsMigrationInitialized = 1) for Active/Trialing subscriptions
            //    so existing tenants retain current operational capabilities.
            // 3. Do NOT grant Planned features and do NOT fabricate historical term entitlement records.
            migrationBuilder.Sql(@"
                INSERT INTO [PlanFeatureEntitlements] ([Id], [PlanId], [FeatureKey], [CreatedAt], [CreatedByUserId])
                SELECT NEWID(), p.[Id], f.[FeatureKey], GETUTCDATE(), NULL
                FROM [Plans] p
                CROSS JOIN (VALUES
                    (N'Features.BranchManagement'),
                    (N'Features.ServiceManagement'),
                    (N'Features.CustomBranding')
                ) AS f([FeatureKey])
                WHERE NOT EXISTS (
                    SELECT 1 FROM [PlanFeatureEntitlements] e
                    WHERE e.[PlanId] = p.[Id] AND e.[FeatureKey] = f.[FeatureKey]
                );

                INSERT INTO [TenantSubscriptionFeatureEntitlements] ([Id], [TenantSubscriptionId], [TenantId], [FeatureKey], [IsMigrationInitialized], [CapturedAt])
                SELECT NEWID(), s.[Id], s.[TenantId], f.[FeatureKey], CAST(1 AS bit), GETUTCDATE()
                FROM [TenantSubscriptions] s
                CROSS JOIN (VALUES
                    (N'Features.BranchManagement'),
                    (N'Features.ServiceManagement'),
                    (N'Features.CustomBranding')
                ) AS f([FeatureKey])
                WHERE NOT EXISTS (
                    SELECT 1 FROM [TenantSubscriptionFeatureEntitlements] e
                    WHERE e.[TenantSubscriptionId] = s.[Id] AND e.[FeatureKey] = f.[FeatureKey]
                );
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FeatureConfigVersions");

            migrationBuilder.DropTable(
                name: "FeatureOverrides");

            migrationBuilder.DropTable(
                name: "GlobalFeatureFlags");

            migrationBuilder.DropTable(
                name: "PlanFeatureEntitlements");

            migrationBuilder.DropTable(
                name: "TenantSubscriptionFeatureEntitlements");

            migrationBuilder.DropTable(
                name: "TenantSubscriptionTermFeatureEntitlements");
        }
    }
}
