using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Taboor_Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddAgentPreferredPresenceStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PreferredPresenceStatus",
                table: "SupportAgentProfiles",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Available");

            migrationBuilder.Sql("""
                UPDATE [SupportAgentProfiles]
                SET [PreferredPresenceStatus] = CASE
                    WHEN [PresenceStatus] IN (N'Available', N'Busy', N'Away') THEN [PresenceStatus]
                    ELSE N'Available'
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PreferredPresenceStatus",
                table: "SupportAgentProfiles");
        }
    }
}
