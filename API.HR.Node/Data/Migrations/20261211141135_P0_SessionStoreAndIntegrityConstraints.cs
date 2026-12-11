using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace API.HR.Node.Data.Migrations;

/// <inheritdoc />
public partial class P0SessionStoreAndIntegrityConstraints : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // P0-06 pre-flight (zero unintended data loss): the new unique indexes must never be
        // created by silently changing or deleting rows. If existing data already violates
        // them, stop with an explicit message; an authorized operator reviews and resolves
        // the duplicates (see Docs/Maturity/P0/P0_Remediation_Register.md, DB-02) and re-runs.
        migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM [WorkflowInstances] WHERE [Status] = 0 GROUP BY [EntityType], [EntityId] HAVING COUNT(*) > 1)
    THROW 50001, 'P0 migration blocked: duplicate RUNNING WorkflowInstances for one entity. Resolve before applying UX_WorkflowInstances_Entity_Running.', 1;
IF EXISTS (SELECT 1 FROM [UserDevices] WHERE [IsActive] = 1 GROUP BY [UserId] HAVING COUNT(*) > 1)
    THROW 50002, 'P0 migration blocked: users with more than one ACTIVE device. Resolve before applying UX_UserDevices_UserId_Active.', 1;
IF EXISTS (SELECT 1 FROM [EmployeeAllowancePeriods] WHERE [IsCurrent] = 1 GROUP BY [EmployeeId] HAVING COUNT(*) > 1)
    THROW 50003, 'P0 migration blocked: employees with more than one CURRENT allowance period. Resolve before applying UX_EmployeeAllowancePeriods_EmployeeId_Current.', 1;
");

        // Idempotent for environments where the column was added outside migrations.
        migrationBuilder.Sql(@"
IF COL_LENGTH(N'dbo.EmployeeBalanceTransactions', N'IdempotencyKey') IS NULL
    ALTER TABLE [EmployeeBalanceTransactions] ADD [IdempotencyKey] nvarchar(128) NULL;
");

        migrationBuilder.CreateTable(
            name: "UserRefreshTokens",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                FamilyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TokenHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                DeviceId = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                FamilyExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ConsumedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                RevocationReason = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                SecurityStampHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                CreatedByIp = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                ConcurrencyStamp = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserRefreshTokens", x => x.Id);
                table.ForeignKey(
                    name: "FK_UserRefreshTokens_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "UX_WorkflowInstances_Entity_Running",
            table: "WorkflowInstances",
            columns: new[] { "EntityType", "EntityId" },
            unique: true,
            filter: "[Status] = 0");

        migrationBuilder.CreateIndex(
            name: "UX_UserDevices_UserId_Active",
            table: "UserDevices",
            column: "UserId",
            unique: true,
            filter: "[IsActive] = 1");

        migrationBuilder.CreateIndex(
            name: "UX_EmployeeBalanceTransactions_Idempotency",
            table: "EmployeeBalanceTransactions",
            columns: new[] { "EmployeeId", "IdempotencyKey" },
            unique: true,
            filter: "[IdempotencyKey] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "UX_EmployeeAllowancePeriods_EmployeeId_Current",
            table: "EmployeeAllowancePeriods",
            column: "EmployeeId",
            unique: true,
            filter: "[IsCurrent] = 1");

        migrationBuilder.CreateIndex(
            name: "IX_UserRefreshTokens_ExpiresAt",
            table: "UserRefreshTokens",
            column: "ExpiresAt");

        migrationBuilder.CreateIndex(
            name: "IX_UserRefreshTokens_FamilyId",
            table: "UserRefreshTokens",
            column: "FamilyId");

        migrationBuilder.CreateIndex(
            name: "IX_UserRefreshTokens_TokenHash",
            table: "UserRefreshTokens",
            column: "TokenHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_UserRefreshTokens_UserId_RevokedAt",
            table: "UserRefreshTokens",
            columns: new[] { "UserId", "RevokedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "UserRefreshTokens");

        migrationBuilder.DropIndex(
            name: "UX_WorkflowInstances_Entity_Running",
            table: "WorkflowInstances");

        migrationBuilder.DropIndex(
            name: "UX_UserDevices_UserId_Active",
            table: "UserDevices");

        migrationBuilder.DropIndex(
            name: "UX_EmployeeBalanceTransactions_Idempotency",
            table: "EmployeeBalanceTransactions");

        migrationBuilder.DropIndex(
            name: "UX_EmployeeAllowancePeriods_EmployeeId_Current",
            table: "EmployeeAllowancePeriods");

        migrationBuilder.DropColumn(
            name: "IdempotencyKey",
            table: "EmployeeBalanceTransactions");
    }
}
