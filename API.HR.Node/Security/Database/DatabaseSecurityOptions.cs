namespace API.HR.Node.Security.Database;

/// <summary>
/// P0-Final (FC-01): centralized database connection policy. These options are the
/// single source of truth for WHICH server/database the application may talk to and
/// under which conditions. They are bound from the "DatabaseSecurity" configuration
/// section and validated on host start (ValidateOnStart).
///
/// Fail-closed design:
/// - When <see cref="EnforceAllowlist"/> is true, <see cref="AllowedServer"/> and
///   <see cref="AllowedDatabase"/> MUST both be set explicitly. An enforced allowlist
///   with an empty entry is rejected (the policy never guesses server or database names).
/// - Testing and Staging environments MUST declare an approved database (allowlist is
///   mandatory there) so no test can ever reach an undeclared server.
/// - There is deliberately no fallback connection string: when validation fails the
///   application refuses to start / refuses to open the connection.
/// </summary>
public sealed class DatabaseSecurityOptions
{
    public const string SectionName = "DatabaseSecurity";

    /// <summary>Master switch: only the allow-listed server/database may be used. Mandatory in all environments.</summary>
    public bool EnforceAllowlist { get; set; } = true;

    /// <summary>Reserved for future multi-server deployments; currently always false (fail closed).</summary>
    public bool AllowExternalServers { get; set; }

    /// <summary>Exact SQL Server instance (Data Source) that connections may target. Case-insensitive.</summary>
    public string AllowedServer { get; set; } = string.Empty;

    /// <summary>Exact database (Initial Catalog) that connections may target. Case-insensitive.</summary>
    public string AllowedDatabase { get; set; } = string.Empty;

    /// <summary>Testing/Staging environments may never be pointed at the production database (always false).</summary>
    public bool AllowTestAccessToProduction { get; set; }

    /// <summary>Permits Database.MigrateAsync on startup. Only honored in Development.</summary>
    public bool AllowAutomaticMigrations { get; set; }

    /// <summary>Permits connections to system catalogs (master) for database creation, only in Development/Testing.</summary>
    public bool AllowAutomaticDatabaseCreation { get; set; }

    /// <summary>
    /// Institutional override for SQL Server certificate validation (TrustServerCertificate=True).
    /// Must stay false in Production; enabling it requires an explicit, reviewed decision
    /// (see Docs/Maturity/P0-Final/Database_Connection_Security_Policy.md).
    /// </summary>
    public bool AllowUnvalidatedCertificates { get; set; }

    /// <summary>Upper bound for Connect Timeout (seconds). 0 disables the cap. Default 30.</summary>
    public int ConnectionTimeoutSeconds { get; set; } = 30;

    /// <summary>Permits SQL Server username/password authentication to the allow-listed server/database. Default false.</summary>
    public bool AllowSqlAuthentication { get; set; }

    public static bool Validate(DatabaseSecurityOptions options)
    {
        if (!options.EnforceAllowlist)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(options.AllowedServer) || string.IsNullOrWhiteSpace(options.AllowedDatabase))
        {
            return false;
        }

        if (options.AllowExternalServers || options.AllowTestAccessToProduction)
        {
            return false;
        }

        if (options.ConnectionTimeoutSeconds <= 0)
        {
            return false;
        }

        return true;
    }
}
