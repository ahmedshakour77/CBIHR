using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace API.HR.Node.Security.Database;

/// <summary>
/// Loads and enforces the independent, deployment-controlled trusted database authorization policy
/// (<c>trusted-database-policy.json</c>) separately from mutable application configuration
/// (<c>appsettings*.json</c>, environment variables, user secrets, command-line arguments).
///
/// Defense-in-depth guarantee:
/// - In Production, <c>trusted-database-policy.json</c> MUST exist and is the sole authority for
///   <see cref="DatabaseSecurityOptions.AllowedServer"/> and <see cref="DatabaseSecurityOptions.AllowedDatabase"/>.
/// - Simultaneous modification of <c>ConnectionStrings:liveDB</c> and <c>DatabaseSecurity:AllowedServer</c>/
///   <c>AllowedDatabase</c> via environment variables, user secrets, or CLI arguments cannot authorize an
///   unintended target and is rejected as a policy conflict.
/// - If <c>trusted-database-policy.json</c> is present in any environment, it is authoritative and
///   immutable against <see cref="IConfiguration"/> overrides.
/// </summary>
public static class TrustedDatabasePolicyProvider
{
    public const string PolicyFileName = "trusted-database-policy.json";

    public static string GetDefaultPolicyPath(string contentRootPath) =>
        Path.Combine(contentRootPath, "App_Data", "Security", PolicyFileName);

    public static DatabaseSecurityOptions ResolveAndValidate(
        IConfiguration configuration,
        string contentRootPath,
        string environmentName,
        string? explicitPolicyFilePath = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentRootPath);

        var appConfigPolicy = configuration.GetSection(DatabaseSecurityOptions.SectionName)
            .Get<DatabaseSecurityOptions>() ?? new DatabaseSecurityOptions();

        var policyPath = explicitPolicyFilePath ?? GetDefaultPolicyPath(contentRootPath);
        var isProduction = DatabaseConnectionValidator.IsProduction(environmentName);
        var isTesting = string.Equals(environmentName, DatabaseConnectionValidator.TestingEnvironment, StringComparison.OrdinalIgnoreCase);

        if ((!isTesting || explicitPolicyFilePath is not null) && File.Exists(policyPath))
        {
            var trusted = LoadFromFile(policyPath);
            EnsureNoConflictingOverrides(trusted, appConfigPolicy);
            EnsureValidPolicy(trusted, environmentName);
            return trusted;
        }

        if (isProduction)
        {
            throw new DatabaseConnectionPolicyException(
                $"Trusted database authorization policy file '{PolicyFileName}' is missing. " +
                "Production startup refuses to trust mutable application configuration alone.");
        }

        // Non-production fallback (Development / Testing / CI) when no trusted policy file is provisioned:
        // still enforces mandatory allowlisting and rejects prohibited flags.
        EnsureValidPolicy(appConfigPolicy, environmentName);
        return appConfigPolicy;
    }

    private static DatabaseSecurityOptions LoadFromFile(string policyPath)
    {
        try
        {
            var json = File.ReadAllText(policyPath);
            var options = JsonSerializer.Deserialize<DatabaseSecurityOptions>(
                json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            if (options is null)
            {
                throw new DatabaseConnectionPolicyException(
                    $"Trusted database authorization policy file '{policyPath}' deserialized to null.");
            }

            return options;
        }
        catch (DatabaseConnectionPolicyException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new DatabaseConnectionPolicyException(
                $"Failed to load trusted database authorization policy '{policyPath}': {ex.GetType().Name}.");
        }
    }

    private static void EnsureNoConflictingOverrides(
        DatabaseSecurityOptions trusted,
        DatabaseSecurityOptions appConfig)
    {
        if (!appConfig.EnforceAllowlist)
        {
            throw new DatabaseConnectionPolicyException(
                "Configuration attempted to disable EnforceAllowlist against the trusted database policy.");
        }

        if (!string.IsNullOrWhiteSpace(appConfig.AllowedServer) &&
            !string.Equals(appConfig.AllowedServer.Trim(), trusted.AllowedServer.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            throw new DatabaseConnectionPolicyException(
                $"Conflicting AllowedServer '{appConfig.AllowedServer}' in application configuration does not match " +
                $"trusted policy server '{trusted.AllowedServer}'.");
        }

        if (!string.IsNullOrWhiteSpace(appConfig.AllowedDatabase) &&
            !string.Equals(appConfig.AllowedDatabase.Trim(), trusted.AllowedDatabase.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            throw new DatabaseConnectionPolicyException(
                $"Conflicting AllowedDatabase '{appConfig.AllowedDatabase}' in application configuration does not match " +
                $"trusted policy database '{trusted.AllowedDatabase}'.");
        }

        if (appConfig.AllowExternalServers || appConfig.AllowTestAccessToProduction)
        {
            throw new DatabaseConnectionPolicyException(
                "Configuration attempted to enable prohibited flags (AllowExternalServers or AllowTestAccessToProduction).");
        }
    }

    private static void EnsureValidPolicy(DatabaseSecurityOptions policy, string environmentName)
    {
        if (!DatabaseSecurityOptions.Validate(policy))
        {
            throw new DatabaseConnectionPolicyException(
                $"DatabaseSecurity policy is invalid for {environmentName} (EnforceAllowlist=true, non-empty AllowedServer/AllowedDatabase, and positive timeout are mandatory).");
        }

        if (DatabaseConnectionValidator.IsProduction(environmentName) &&
            (policy.AllowAutomaticMigrations || policy.AllowAutomaticDatabaseCreation || policy.AllowUnvalidatedCertificates))
        {
            throw new DatabaseConnectionPolicyException(
                "Production trusted database policy prohibits AllowAutomaticMigrations, AllowAutomaticDatabaseCreation, and AllowUnvalidatedCertificates.");
        }
    }
}
