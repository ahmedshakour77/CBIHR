using Microsoft.Data.SqlClient;

namespace API.HR.Node.Security.Database;

/// <summary>
/// P0-Final (FC-01): fail-closed validation of SQL Server connection strings against
/// the centralized <see cref="DatabaseSecurityOptions"/> policy.
///
/// The validator is pure and synchronous (string parsing only — never opens a network
/// connection), which makes the whole policy directly unit-testable with synthetic
/// connection strings.
///
/// Rejects, among others:
/// - unparseable / ambiguous connection strings;
/// - any server or database other than the allow-listed ones (when enforced);
/// - file-attached databases (AttachDBFilename) and user-instance tricks;
/// - failover partners or network libraries that would reroute or alter the connection;
/// - inline SQL credentials (only integrated / AD authentication is permitted);
/// - system catalogs (master/model/msdb/tempdb) outside an approved database-creation flow;
/// - any connection from a Testing/Staging environment that is not explicitly allow-listed;
/// - Production connections without encryption and certificate validation (FC-04).
/// </summary>
public static class DatabaseConnectionValidator
{
    public const string ProductionEnvironment = "Production";
    public const string TestingEnvironment = "Testing";
    public const string StagingEnvironment = "Staging";

    private static readonly string[] SystemCatalogs = ["master", "model", "msdb", "tempdb"];

    public static DatabaseConnectionValidationResult Validate(
        string connectionString, DatabaseSecurityOptions policy, string environmentName)
    {
        ArgumentNullException.ThrowIfNull(policy);

        SqlConnectionStringBuilder builder;
        try
        {
            builder = new SqlConnectionStringBuilder(connectionString);
        }
        catch (Exception ex)
        {
            return DatabaseConnectionValidationResult.Rejected(
                $"Connection string could not be parsed ({ex.GetType().Name}). Refusing ambiguous connection settings.");
        }

        // Inline SQL credentials are rejected unless AllowSqlAuthentication is explicitly enabled.
        if (!policy.AllowSqlAuthentication)
        {
            if (!string.IsNullOrEmpty(builder.UserID) || !string.IsNullOrEmpty(builder.Password))
            {
                return DatabaseConnectionValidationResult.Rejected(
                    "Inline SQL credentials are not permitted; use integrated / Active Directory authentication.");
            }

            if (!builder.IntegratedSecurity &&
                builder.Authentication != SqlAuthenticationMethod.ActiveDirectoryIntegrated &&
                builder.Authentication != SqlAuthenticationMethod.ActiveDirectoryDefault)
            {
                return DatabaseConnectionValidationResult.Rejected(
                    $"Authentication mode '{builder.Authentication}' is not permitted; only integrated authentication is allowed.");
            }
        }

        // File-attached databases, user instances, and in-proc connections can redirect storage anywhere.
        if (!string.IsNullOrWhiteSpace(builder.AttachDBFilename))
        {
            return DatabaseConnectionValidationResult.Rejected(
                "AttachDBFilename is not permitted; the database must be a named catalog on the approved server.");
        }

        if (builder.UserInstance)
        {
            return DatabaseConnectionValidationResult.Rejected(
                "User Instance=True is not permitted; the database must be a named catalog on the approved server.");
        }

        // A non-default network library or an in-proc (context) connection changes how or
        // where the client connects. Microsoft.Data.SqlClient no longer surfaces these as
        // typed builder properties, so scan the raw keywords (the parser still accepts them).
        if (ContainsKeyword(connectionString, "Network Library") ||
            ContainsKeyword(connectionString, "Context Connection"))
        {
            return DatabaseConnectionValidationResult.Rejected(
                "Network Library / Context Connection keywords are not permitted; only the default TCP client is allowed.");
        }

        if (policy.AllowExternalServers)
        {
            return DatabaseConnectionValidationResult.Rejected(
                "AllowExternalServers is permanently prohibited; only the single allow-listed server is permitted.");
        }

        if (policy.AllowTestAccessToProduction)
        {
            return DatabaseConnectionValidationResult.Rejected(
                "AllowTestAccessToProduction is permanently prohibited; test environments must remain isolated.");
        }

        // Mandatory allowlist in EVERY environment (Production, Development, Testing, Staging).
        if (!policy.EnforceAllowlist)
        {
            return DatabaseConnectionValidationResult.Rejected(
                $"{environmentName} must declare its approved database via DatabaseSecurity:EnforceAllowlist=true " +
                "with AllowedServer/AllowedDatabase. Unrestricted database connections are not permitted in any environment.");
        }

        if (string.IsNullOrWhiteSpace(policy.AllowedServer) || string.IsNullOrWhiteSpace(policy.AllowedDatabase))
        {
            return DatabaseConnectionValidationResult.Rejected(
                "EnforceAllowlist is enabled but AllowedServer/AllowedDatabase is empty. The policy is fail-closed " +
                "and never guesses server or database names.");
        }

        if (!ServerEquals(builder.DataSource, policy.AllowedServer))
        {
            return DatabaseConnectionValidationResult.Rejected(
                $"Server '{builder.DataSource}' is not the approved server '{policy.AllowedServer}'.");
        }

        var isAllowedMasterCreation =
            string.Equals(builder.InitialCatalog, "master", StringComparison.OrdinalIgnoreCase) &&
            policy.AllowAutomaticDatabaseCreation &&
            !IsProduction(environmentName);

        if (!isAllowedMasterCreation &&
            !string.Equals(builder.InitialCatalog, policy.AllowedDatabase, StringComparison.OrdinalIgnoreCase))
        {
            return DatabaseConnectionValidationResult.Rejected(
                $"Database '{builder.InitialCatalog}' is not the approved database '{policy.AllowedDatabase}'.");
        }

        // A failover partner is a second, unapproved network endpoint.
        if (!string.IsNullOrWhiteSpace(builder.FailoverPartner) &&
            !ServerEquals(builder.FailoverPartner, policy.AllowedServer))
        {
            return DatabaseConnectionValidationResult.Rejected(
                $"Failover partner '{builder.FailoverPartner}' is not an approved server.");
        }

        // System catalogs may only be touched by an approved database-creation flow
        // (EF uses a master connection to CREATE DATABASE), never in Production.
        if (IsSystemCatalog(builder.InitialCatalog) &&
            !(policy.AllowAutomaticDatabaseCreation && !IsProduction(environmentName)))
        {
            return DatabaseConnectionValidationResult.Rejected(
                $"Connections to the system catalog '{builder.InitialCatalog}' are not permitted in {environmentName}.");
        }

        // FC-04: Production always encrypts and validates the SQL Server certificate, and
        // forbids automatic migrations, automatic database creation, or certificate overrides.
        if (IsProduction(environmentName))
        {
            if (policy.AllowAutomaticMigrations || policy.AllowAutomaticDatabaseCreation)
            {
                return DatabaseConnectionValidationResult.Rejected(
                    "AllowAutomaticMigrations and AllowAutomaticDatabaseCreation are prohibited in Production.");
            }

            if (policy.AllowUnvalidatedCertificates)
            {
                return DatabaseConnectionValidationResult.Rejected(
                    "AllowUnvalidatedCertificates is prohibited in Production; provision a trusted SQL Server certificate.");
            }

            if (!builder.Encrypt)
            {
                return DatabaseConnectionValidationResult.Rejected(
                    "Production requires Encrypt=true for SQL Server connections.");
            }

            if (builder.TrustServerCertificate)
            {
                return DatabaseConnectionValidationResult.Rejected(
                    "Production requires SQL Server certificate validation (TrustServerCertificate=false). " +
                    "Do not disable certificate validation to fix a connection problem; provision a trusted " +
                    "certificate instead (see Docs/Maturity/P0-Final/Database_Connection_Security_Policy.md).");
            }
        }

        if (policy.ConnectionTimeoutSeconds > 0 &&
            (builder.ConnectTimeout <= 0 || builder.ConnectTimeout > policy.ConnectionTimeoutSeconds))
        {
            return DatabaseConnectionValidationResult.Rejected(
                $"Connect Timeout {builder.ConnectTimeout}s exceeds the policy maximum of {policy.ConnectionTimeoutSeconds}s.");
        }

        return DatabaseConnectionValidationResult.Allowed;
    }

    public static void ValidateOrThrow(string connectionString, DatabaseSecurityOptions policy, string environmentName)
    {
        var result = Validate(connectionString, policy, environmentName);
        if (!result.IsAllowed)
        {
            throw new DatabaseConnectionPolicyException(result.RejectionReason!);
        }
    }

    /// <summary>
    /// Creates a closed <see cref="SqlConnection"/> only after validating the connection string
    /// against the trusted database policy, preventing raw ADO.NET bypasses.
    /// </summary>
    public static SqlConnection CreateValidatedConnection(
        string connectionString, DatabaseSecurityOptions policy, string environmentName)
    {
        ValidateOrThrow(connectionString, policy, environmentName);
        return new SqlConnection(connectionString);
    }

    public static bool IsProduction(string environmentName) =>
        string.Equals(environmentName, ProductionEnvironment, StringComparison.OrdinalIgnoreCase);

    public static bool IsTestingLikeEnvironment(string environmentName) =>
        string.Equals(environmentName, TestingEnvironment, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(environmentName, StagingEnvironment, StringComparison.OrdinalIgnoreCase);

    private static bool IsSystemCatalog(string? initialCatalog) =>
        !string.IsNullOrWhiteSpace(initialCatalog) &&
        SystemCatalogs.Contains(initialCatalog.Trim(), StringComparer.OrdinalIgnoreCase);

    private static bool ContainsKeyword(string connectionString, string keyword) =>
        connectionString.Contains(keyword, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Compares server names with a small normalization of well-known local aliases so
    /// "localhost", "." and "(local)" are treated as the same endpoint. Everything else
    /// must match exactly (instance name included) — no fuzzy matching of remote hosts.
    /// </summary>
    private static bool ServerEquals(string actual, string allowed)
    {
        return string.Equals(NormalizeServer(actual), NormalizeServer(allowed), StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeServer(string? server)
    {
        if (string.IsNullOrWhiteSpace(server))
        {
            return string.Empty;
        }

        var value = server.Trim();
        return value is "." or "(local)" or "127.0.0.1" or "::1" ? "localhost" : value;
    }
}

public sealed record DatabaseConnectionValidationResult(bool IsAllowed, string? RejectionReason)
{
    public static readonly DatabaseConnectionValidationResult Allowed = new(true, null);

    public static DatabaseConnectionValidationResult Rejected(string reason) => new(false, reason);
}

/// <summary>Thrown when a connection attempt violates the centralized database connection policy.</summary>
public sealed class DatabaseConnectionPolicyException : InvalidOperationException
{
    public DatabaseConnectionPolicyException(string reason)
        : base($"Database connection rejected by DatabaseConnectionPolicy (fail closed, no fallback): {reason}")
    {
    }
}
