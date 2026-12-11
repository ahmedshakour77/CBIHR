namespace API.HR.Node.Security.Database;

/// <summary>
/// P0-Final (FC-01 §2.6): migration and schema-modification safety. Destructive or
/// schema-changing database operations are forbidden in Production and Testing; they may
/// only run in Development, and only when explicitly enabled. Production migrations run
/// exclusively through the approved deployment procedure (reviewed idempotent SQL scripts).
/// </summary>
public static class DatabaseMaintenanceGuard
{
    public const string Migrate = "Database.Migrate";
    public const string MigrateAsync = "Database.MigrateAsync";
    public const string EnsureCreated = "Database.EnsureCreated";
    public const string EnsureDeleted = "Database.EnsureDeleted";
    public const string DropDatabase = "DropDatabase";

    /// <summary>
    /// Throws <see cref="DatabaseConnectionPolicyException"/> when the operation is not
    /// permitted for the current environment/policy. Non-destructive operations are
    /// always allowed.
    /// </summary>
    public static void ThrowIfNotAllowed(string operation, DatabaseSecurityOptions policy, string environmentName)
    {
        var schemaChanging = operation is Migrate or MigrateAsync or EnsureCreated or EnsureDeleted or DropDatabase;
        if (!schemaChanging)
        {
            return;
        }

        if (DatabaseConnectionValidator.IsProduction(environmentName) ||
            DatabaseConnectionValidator.IsTestingLikeEnvironment(environmentName))
        {
            throw new DatabaseConnectionPolicyException(
                $"{operation} is not permitted in {environmentName}. Production migrations must be applied through " +
                "the approved deployment procedure using reviewable idempotent SQL scripts.");
        }

        if (!policy.AllowAutomaticMigrations)
        {
            throw new DatabaseConnectionPolicyException(
                $"{operation} is not permitted because DatabaseSecurity:AllowAutomaticMigrations is false. " +
                "Enable it explicitly for the Development environment only.");
        }
    }
}
