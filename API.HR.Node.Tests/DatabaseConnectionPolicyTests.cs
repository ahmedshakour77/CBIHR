using API.HR.Node.Security.Database;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace API.HR.Node.Tests;

/// <summary>
/// P0-Final (FC-01 §2.8): acceptance tests for the centralized, fail-closed database
/// connection policy. Every test here uses SYNTHETIC connection strings and never opens
/// a network connection — the validator is pure string parsing, and the interceptor
/// tests throw before the connection would open.
/// </summary>
public sealed class DatabaseConnectionPolicyTests
{
    private static readonly DatabaseSecurityOptions DevPolicy = new()
    {
        EnforceAllowlist = true,
        AllowedServer = "sql01.internal",
        AllowedDatabase = "HR_Approved"
    };

    private const string ApprovedConnection =
        "Server=sql01.internal;Database=HR_Approved;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=15";

    [Fact]
    public void Approved_connection_passes()
    {
        var result = DatabaseConnectionValidator.Validate(ApprovedConnection, DevPolicy, "Development");

        result.IsAllowed.Should().BeTrue(result.RejectionReason);
    }

    [Fact]
    public void External_sql_server_is_rejected()
    {
        var result = DatabaseConnectionValidator.Validate(
            "Server=evil.external.host;Database=HR_Approved;Trusted_Connection=True", DevPolicy, "Development");

        result.IsAllowed.Should().BeFalse();
        result.RejectionReason.Should().Contain("not the approved server");
    }

    [Fact]
    public void Wrong_database_name_is_rejected()
    {
        var result = DatabaseConnectionValidator.Validate(
            "Server=sql01.internal;Database=Other_Database;Trusted_Connection=True", DevPolicy, "Development");

        result.IsAllowed.Should().BeFalse();
        result.RejectionReason.Should().Contain("not the approved database");
    }

    [Fact]
    public void Unauthorized_sql_instance_is_rejected()
    {
        // Same host, different instance name — a different endpoint entirely.
        var result = DatabaseConnectionValidator.Validate(
            "Server=sql01.internal\\SECONDARY;Database=HR_Approved;Trusted_Connection=True", DevPolicy, "Development");

        result.IsAllowed.Should().BeFalse();
    }

    [Fact]
    public void Connection_string_override_via_attachdbfilename_is_rejected()
    {
        var result = DatabaseConnectionValidator.Validate(
            "Server=sql01.internal;Database=HR_Approved;Trusted_Connection=True;AttachDbFilename=C:\\data\\stolen.mdf", DevPolicy, "Development");

        result.IsAllowed.Should().BeFalse();
        result.RejectionReason.Should().Contain("AttachDBFilename");
    }

    [Fact]
    public void Unapproved_failover_partner_is_rejected()
    {
        var result = DatabaseConnectionValidator.Validate(
            "Server=sql01.internal;Database=HR_Approved;Trusted_Connection=True;Failover Partner=dr.external.host", DevPolicy, "Development");

        result.IsAllowed.Should().BeFalse();
        result.RejectionReason.Should().Contain("Failover");
    }

    [Fact]
    public void Production_database_access_from_testing_is_rejected()
    {
        // The test environment declares its own approved (test) database; an attempt to
        // point it at the production server is an allow-list mismatch and fails closed.
        var testPolicy = new DatabaseSecurityOptions
        {
            EnforceAllowlist = true,
            AllowedServer = "sql01.internal",
            AllowedDatabase = "HR_IntegrationTests"
        };

        var attempt = DatabaseConnectionValidator.Validate(
            "Server=sql01.internal;Database=HR_Production;Trusted_Connection=True", testPolicy, "Testing");

        attempt.IsAllowed.Should().BeFalse();
    }

    [Fact]
    public void Testing_environment_requires_an_explicit_allowlist()
    {
        var withoutAllowlist = new DatabaseSecurityOptions { EnforceAllowlist = false };

        var result = DatabaseConnectionValidator.Validate(ApprovedConnection, withoutAllowlist, "Testing");

        result.IsAllowed.Should().BeFalse();
        result.RejectionReason.Should().Contain("must declare its approved database");
    }

    [Fact]
    public void Automatic_migration_is_rejected_in_production()
    {
        var act = () => DatabaseMaintenanceGuard.ThrowIfNotAllowed(
            DatabaseMaintenanceGuard.MigrateAsync, DevPolicy, "Production");

        act.Should().Throw<DatabaseConnectionPolicyException>()
            .WithMessage("*not permitted in Production*");
    }

    [Fact]
    public void Automatic_migration_is_rejected_in_testing()
    {
        var act = () => DatabaseMaintenanceGuard.ThrowIfNotAllowed(
            DatabaseMaintenanceGuard.MigrateAsync, DevPolicy, "Testing");

        act.Should().Throw<DatabaseConnectionPolicyException>();
    }

    [Fact]
    public void Automatic_migration_requires_explicit_opt_in_even_in_development()
    {
        var closedPolicy = new DatabaseSecurityOptions { AllowAutomaticMigrations = false };

        var act = () => DatabaseMaintenanceGuard.ThrowIfNotAllowed(
            DatabaseMaintenanceGuard.MigrateAsync, closedPolicy, "Development");

        act.Should().Throw<DatabaseConnectionPolicyException>();
    }

    [Theory]
    [InlineData(DatabaseMaintenanceGuard.Migrate)]
    [InlineData(DatabaseMaintenanceGuard.MigrateAsync)]
    [InlineData(DatabaseMaintenanceGuard.EnsureCreated)]
    [InlineData(DatabaseMaintenanceGuard.EnsureDeleted)]
    [InlineData(DatabaseMaintenanceGuard.DropDatabase)]
    public void Schema_changing_operations_are_blocked_in_production_and_testing(string operation)
    {
        foreach (var environment in new[] { "Production", "Testing", "Staging" })
        {
            var act = () => DatabaseMaintenanceGuard.ThrowIfNotAllowed(operation, DevPolicy, environment);
            act.Should().Throw<DatabaseConnectionPolicyException>($"{operation} must be blocked in {environment}");
        }
    }

    [Fact]
    public void Inline_sql_credentials_are_rejected()
    {
        var result = DatabaseConnectionValidator.Validate(
            "Server=sql01.internal;Database=HR_Approved;User Id=sa;Password=Whatever123", DevPolicy, "Development");

        result.IsAllowed.Should().BeFalse();
        result.RejectionReason.Should().Contain("credentials");
    }

    [Fact]
    public void Enforced_allowlist_with_empty_entries_fails_closed()
    {
        var empty = new DatabaseSecurityOptions { EnforceAllowlist = true };

        var result = DatabaseConnectionValidator.Validate(ApprovedConnection, empty, "Development");

        result.IsAllowed.Should().BeFalse();
        result.RejectionReason.Should().Contain("never guesses");
    }

    [Fact]
    public void Excessive_connect_timeout_is_rejected()
    {
        var policy = new DatabaseSecurityOptions { ConnectionTimeoutSeconds = 30 };

        var result = DatabaseConnectionValidator.Validate(
            "Server=sql01.internal;Database=HR_Approved;Trusted_Connection=True;Connect Timeout=120", policy, "Development");

        result.IsAllowed.Should().BeFalse();
    }

    [Fact]
    public void System_catalog_check_fires_when_allowlist_not_enforced()
    {
        var openPolicy = new DatabaseSecurityOptions { EnforceAllowlist = false };
        var encrypted = "Server=sql01.internal;Database=master;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=False";

        var result = DatabaseConnectionValidator.Validate(encrypted, openPolicy, "Production");

        result.IsAllowed.Should().BeFalse();
        result.RejectionReason.Should().Contain("system catalog");
    }

    [Fact]
    public void System_catalog_is_blocked_even_with_creation_flag_in_production()
    {
        var policy = new DatabaseSecurityOptions { AllowAutomaticDatabaseCreation = true };

        var result = DatabaseConnectionValidator.Validate(
            "Server=sql01.internal;Database=master;Trusted_Connection=True", policy, "Production");

        result.IsAllowed.Should().BeFalse();
    }

    [Fact]
    public void Unparseable_connection_string_is_rejected()
    {
        var result = DatabaseConnectionValidator.Validate("not a connection string at all;;;", DevPolicy, "Development");

        result.IsAllowed.Should().BeFalse();
    }

    // ---- FC-04: certificate validation is enforced in Production (fail closed) ----

    [Fact]
    public void Production_rejects_unencrypted_connections()
    {
        var result = DatabaseConnectionValidator.Validate(
            "Server=sql01.internal;Database=HR_Approved;Trusted_Connection=True;Encrypt=False", DevPolicy, "Production");

        result.IsAllowed.Should().BeFalse();
        result.RejectionReason.Should().Contain("Encrypt=true");
    }

    [Fact]
    public void Production_rejects_trust_server_certificate()
    {
        var result = DatabaseConnectionValidator.Validate(
            "Server=sql01.internal;Database=HR_Approved;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True", DevPolicy, "Production");

        result.IsAllowed.Should().BeFalse();
        result.RejectionReason.Should().Contain("certificate validation");
    }

    [Fact]
    public void Production_certificate_override_requires_explicit_institutional_decision()
    {
        var overridePolicy = new DatabaseSecurityOptions { AllowUnvalidatedCertificates = true };

        var stillEncrypted = DatabaseConnectionValidator.Validate(
            "Server=sql01.internal;Database=HR_Approved;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=True",
            overridePolicy, "Production");
        stillEncrypted.IsAllowed.Should().BeTrue("the reviewed override permits TSC only when explicitly enabled");

        var unencrypted = DatabaseConnectionValidator.Validate(
            "Server=sql01.internal;Database=HR_Approved;Trusted_Connection=True;Encrypt=False;TrustServerCertificate=True",
            overridePolicy, "Production");
        unencrypted.IsAllowed.Should().BeFalse("there is no override for disabling encryption itself");
    }

    // ---- Guard interceptor: blocks before any network I/O, on both open paths ----

    [Fact]
    public void Guard_interceptor_blocks_disallowed_connection_synchronously()
    {
        var interceptor = new DatabaseConnectionGuardInterceptor(DevPolicy, "Development");
        using var connection = new SqlConnection(
            "Server=evil.external.host;Database=HR_Approved;Trusted_Connection=True");

        var act = () => interceptor.ConnectionOpening(connection, CreateEventData(connection), default);

        act.Should().Throw<DatabaseConnectionPolicyException>();
        connection.State.Should().Be(System.Data.ConnectionState.Closed, "the guard throws before the network is touched");
    }

    [Fact]
    public async Task Guard_interceptor_blocks_disallowed_connection_asynchronously()
    {
        var interceptor = new DatabaseConnectionGuardInterceptor(DevPolicy, "Development");
        using var connection = new SqlConnection(
            "Server=evil.external.host;Database=HR_Approved;Trusted_Connection=True");

        var act = () => interceptor.ConnectionOpeningAsync(
            connection, CreateEventData(connection), default).AsTask();

        await act.Should().ThrowAsync<DatabaseConnectionPolicyException>();
        connection.State.Should().Be(System.Data.ConnectionState.Closed);
    }

    [Fact]
    public void Guard_interceptor_allows_approved_connection()
    {
        var interceptor = new DatabaseConnectionGuardInterceptor(DevPolicy, "Development");
        using var connection = new SqlConnection(ApprovedConnection);

        var act = () => interceptor.ConnectionOpening(connection, CreateEventData(connection), default);

        act.Should().NotThrow();
    }

    [Fact]
    public void Failed_validation_offers_no_fallback_connection()
    {
        // Fail closed: ValidateOrThrow surfaces the rejection; the caller must fix the
        // configuration explicitly — the policy object itself never carries a fallback.
        var act = () => DatabaseConnectionValidator.ValidateOrThrow(
            "Server=elsewhere;Database=X;Trusted_Connection=True", DevPolicy, "Development");

        act.Should().Throw<DatabaseConnectionPolicyException>();
        DevPolicy.Should().NotBeNull();
        // The only way through is an explicit, reviewed configuration change:
        var corrected = DatabaseConnectionValidator.Validate(ApprovedConnection, DevPolicy, "Development");
        corrected.IsAllowed.Should().BeTrue();
    }

    private static ConnectionEventData CreateEventData(SqlConnection connection) =>
        new(null!, null!, connection, null, Guid.NewGuid(), false, DateTimeOffset.UtcNow);
}
