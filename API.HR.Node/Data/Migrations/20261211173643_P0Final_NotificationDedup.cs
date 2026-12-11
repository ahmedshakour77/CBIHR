using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace API.HR.Node.Data.Migrations;

/// <inheritdoc />
public partial class _20261211173643_P0Final_NotificationDedup : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "DedupKey",
            table: "UserNotifications",
            type: "nvarchar(128)",
            maxLength: 128,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_UserNotifications_DedupKey",
            table: "UserNotifications",
            column: "DedupKey",
            unique: true,
            filter: "[DedupKey] IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_UserNotifications_DedupKey",
            table: "UserNotifications");

        migrationBuilder.DropColumn(
            name: "DedupKey",
            table: "UserNotifications");
    }
}
