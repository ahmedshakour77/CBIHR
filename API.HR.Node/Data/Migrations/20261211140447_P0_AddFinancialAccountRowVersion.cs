using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace API.HR.Node.Data.Migrations;

/// <inheritdoc />
public partial class P0AddFinancialAccountRowVersion : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Idempotent: some environments already carry this column (added outside
        // migrations), which is exactly the drift this migration records. Adding a
        // rowversion column never changes existing data.
        migrationBuilder.Sql(@"
IF COL_LENGTH(N'dbo.EmployeeFinancialAccounts', N'RowVersion') IS NULL
    ALTER TABLE [EmployeeFinancialAccounts] ADD [RowVersion] rowversion NOT NULL;
");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(@"
IF COL_LENGTH(N'dbo.EmployeeFinancialAccounts', N'RowVersion') IS NOT NULL
    ALTER TABLE [EmployeeFinancialAccounts] DROP COLUMN [RowVersion];
");
    }
}
