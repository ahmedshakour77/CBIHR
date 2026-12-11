using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace API.HR.Node.Security.Database;

/// <summary>
/// P0-Final (FC-01): centralized guard applied to EVERY database connection before it
/// opens — EF Core DbContext, IDbContextFactory, background/hosted services, migrations,
/// import services and audit services all funnel through DbConnection.Open/OpenAsync and
/// therefore through this interceptor. It covers the synchronous and asynchronous open
/// paths, and it works on top of (not instead of) the startup validation in Program.cs:
/// the resolved connection string is validated once at startup, and every physical open
/// is re-validated here, so a policy change or a hand-built connection cannot bypass the
/// policy through any programmatic path.
///
/// The interceptor throws before the connection opens, so a rejected connection never
/// touches the network.
/// </summary>
public sealed class DatabaseConnectionGuardInterceptor : DbConnectionInterceptor
{
    private readonly DatabaseSecurityOptions _policy;
    private readonly string _environmentName;
    private readonly ILogger<DatabaseConnectionGuardInterceptor>? _logger;

    public DatabaseConnectionGuardInterceptor(
        DatabaseSecurityOptions policy,
        string environmentName,
        ILogger<DatabaseConnectionGuardInterceptor>? logger = null)
    {
        _policy = policy;
        _environmentName = environmentName;
        _logger = logger;
    }

    public override InterceptionResult ConnectionOpening(
        DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
    {
        Guard(connection);
        return base.ConnectionOpening(connection, eventData, result);
    }

    public override ValueTask<InterceptionResult> ConnectionOpeningAsync(
        DbConnection connection, ConnectionEventData eventData, InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        Guard(connection);
        return base.ConnectionOpeningAsync(connection, eventData, result, cancellationToken);
    }

    private void Guard(DbConnection connection)
    {
        var verdict = DatabaseConnectionValidator.Validate(connection.ConnectionString, _policy, _environmentName);
        if (verdict.IsAllowed)
        {
            return;
        }

        _logger?.LogError(
            "Database connection blocked by the centralized connection policy. Reason: {Reason}",
            verdict.RejectionReason);

        throw new DatabaseConnectionPolicyException(verdict.RejectionReason!);
    }
}
