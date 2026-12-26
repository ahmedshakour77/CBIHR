using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore.Diagnostics;
using API.HR.Node.Data;
using API.HR.Node.Security;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace API.HR.Node.Tests;

/// <summary>
/// Refuses to open any database connection other than the isolated LocalDB test
/// database. This runs inside EF Core itself, so it holds whatever connection string
/// configuration resolves (user secrets, environment, appsettings).
/// </summary>
public sealed class LocalDbOnlyConnectionGuard : DbConnectionInterceptor
{
    private static void Check(DbConnection connection)
    {
        var target = new SqlConnectionStringBuilder(connection.ConnectionString);
        if (!target.DataSource.Contains("(localdb)", StringComparison.OrdinalIgnoreCase) ||
            !(string.Equals(target.InitialCatalog, IsolatedAppFactory.TestDatabase, StringComparison.Ordinal) ||
              // EF connects to LocalDB master only to CREATE the test database.
              string.Equals(target.InitialCatalog, "master", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException(
                "Integration tests may only connect to the isolated LocalDB test database; connection refused. " +
                $"(target is LocalDB: {target.DataSource.Contains("(localdb)", StringComparison.OrdinalIgnoreCase)}, " +
                $"catalog is test database: {string.Equals(target.InitialCatalog, IsolatedAppFactory.TestDatabase, StringComparison.Ordinal)}, " +
                $"catalog: {target.InitialCatalog})");
        }
    }

    public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
    {
        Check(connection);
        return result;
    }

    public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        Check(connection);
        return ValueTask.FromResult(result);
    }
}

/// <summary>
/// Boots the real application against a disposable LocalDB database (never the
/// configured live/default database) so endpoint metadata and HTTP behaviour can be
/// checked end to end. Requires SQL Server LocalDB (Windows CI job).
/// </summary>
public sealed class IsolatedAppFactory : WebApplicationFactory<Program>
{
    public const string TestDatabase = "API_HR_Node_P0_EndpointTests";
    private const string LocalDbConnection =
        "Server=(localdb)\\MSSQLLocalDB;Database=" + TestDatabase + ";Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true";

    public IsolatedAppFactory()
    {
        // Environment variables outrank every appsettings*.json file, so the app cannot
        // resolve the real connection strings while these are set.
        Environment.SetEnvironmentVariable("ConnectionStrings__liveDB", LocalDbConnection);
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", LocalDbConnection);
        Environment.SetEnvironmentVariable("Database__MigrateOnStartup", "true");
        Environment.SetEnvironmentVariable("TelegramBot__Enabled", "false");
        Environment.SetEnvironmentVariable("Licensing__QuestPdf", "Community");

        // P0-Final (FC-01): declare the approved test database through the same centralized
        // policy the application enforces — Testing environments MUST allow-list their
        // database, so a misconfigured test host fails closed instead of drifting.
        // AllowAutomaticMigrations + AllowAutomaticDatabaseCreation are the explicit,
        // fully-gated opt-in that lets the app migrate ONLY this disposable test database.
        Environment.SetEnvironmentVariable("DatabaseSecurity__EnforceAllowlist", "true");
        Environment.SetEnvironmentVariable("DatabaseSecurity__AllowedServer", "(localdb)\\MSSQLLocalDB");
        Environment.SetEnvironmentVariable("DatabaseSecurity__AllowedDatabase", TestDatabase);
        Environment.SetEnvironmentVariable("DatabaseSecurity__AllowAutomaticDatabaseCreation", "true");
        Environment.SetEnvironmentVariable("DatabaseSecurity__AllowAutomaticMigrations", "true");
        // P0-Final (FC-02): enable the test-only auth scheme for positive-path tests.
        // (Testing environment + this flag are both re-checked by the handler itself.)
        Environment.SetEnvironmentVariable("Testing__EnableTestAuth", "true");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureTestServices(services =>
        {
            // Applies to AddDbContext and AddDbContextFactory registrations alike.
            services.ConfigureDbContext<ApplicationDbContext>(o => o.AddInterceptors(new LocalDbOnlyConnectionGuard()));
        });
        builder.ConfigureServices(services =>
        {
            // Background workers that call external services are not needed here.
            foreach (var hosted in services.Where(d => d.ServiceType == typeof(IHostedService)).ToList())
            {
                var impl = hosted.ImplementationType?.FullName ?? hosted.ImplementationFactory?.Method.ReturnType.FullName ?? string.Empty;
                if (impl.Contains("Telegram") || impl.Contains("AmlConnectivity"))
                {
                    services.Remove(hosted);
                }
            }
        });
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        var host = base.CreateHost(builder);

        // Hard guard: refuse to continue if anything other than LocalDB was resolved.
        using var scope = host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var cs = db.Database.GetConnectionString() ?? string.Empty;
        if (!cs.Contains("(localdb)", StringComparison.OrdinalIgnoreCase) || !cs.Contains(TestDatabase, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Integration tests must run against the isolated LocalDB test database only.");
        }

        return host;
    }
}

[CollectionDefinition("IsolatedAppCollection")]
public sealed class IsolatedAppCollection : ICollectionFixture<IsolatedAppFactory>
{
}

[Trait("Category", "Integration")]
[Collection("IsolatedAppCollection")]
public sealed class EndpointAuthorizationMatrixTests(IsolatedAppFactory factory)
{
    /// <summary>Endpoints that are intentionally reachable without a session (documented in P0_Authorization_Matrix.md).</summary>
    private static readonly string[] ExpectedAnonymousPrefixes =
    [
        "/api/auth/",                     // login, refresh, logout, AD/Microsoft/passkey ceremonies (pre-session)
        "/api/network/aml-connectivity",  // pre-login probe: decides whether domain sign-in is offered
        "/api/canva/callback",            // OAuth redirect target; protected by the one-time state value
        "/api/systems/verify-code",       // server-to-server Mini-App SSO code exchange; authenticated by clientId + clientSecret
        "/api/csp-report"                 // FC-06: browser CSP violation reports carry no credentials by design
    ];

    private IReadOnlyList<RouteEndpoint> ApiEndpoints() =>
        factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => Route(e).StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
            .ToList();

    private static string Route(RouteEndpoint e) => "/" + (e.RoutePattern.RawText ?? string.Empty).Trim('/');

    [Fact]
    public void SEC_AUTHZ_02_EveryApiEndpoint_RequiresAuthorization_OrIsAnExplicitlyListedPublicEndpoint()
    {
        var endpoints = ApiEndpoints();
        endpoints.Should().NotBeEmpty();

        var unexpectedAnonymous = endpoints
            .Where(e =>
            {
                var allowsAnonymous = e.Metadata.GetMetadata<IAllowAnonymous>() is not null;
                var hasAuthorize = e.Metadata.GetOrderedMetadata<IAuthorizeData>().Any()
                                   || e.Metadata.GetOrderedMetadata<AuthorizationPolicy>().Any();
                if (hasAuthorize && !allowsAnonymous) return false;
                return !ExpectedAnonymousPrefixes.Any(p => Route(e).StartsWith(p, StringComparison.OrdinalIgnoreCase));
            })
            .Select(e => $"{string.Join(',', e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])} {Route(e)}")
            .ToList();

        unexpectedAnonymous.Should().BeEmpty("deny-by-default: every API endpoint needs authorization unless it is a documented public endpoint");
    }

    [Theory]
    [InlineData("POST", "/api/courses", Permissions.CoursesEdit)]
    public void SEC_AUTHZ_03_PrivilegedFunctions_RequireTheirFeaturePermission(string method, string route, string policy)
    {
        var endpoint = ApiEndpoints().FirstOrDefault(e =>
            Route(e).Equals(route, StringComparison.OrdinalIgnoreCase) &&
            (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains(method) ?? false));

        endpoint.Should().NotBeNull($"{method} {route} should exist");
        endpoint!.Metadata.GetOrderedMetadata<IAuthorizeData>().Select(a => a.Policy)
            .Should().Contain(policy);
    }

    [Theory]
    [InlineData("/api/leaves")]
    [InlineData("/api/courses")]
    [InlineData("/api/national-cards/1")]
    [InlineData("/api/employee-documents/passport")]
    public async Task SEC_AUTHZ_02_UnauthenticatedRequests_AreRejected(string path)
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync(path);

        response.StatusCode.Should().BeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden, HttpStatusCode.Redirect, HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed);
        response.StatusCode.Should().NotBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task SEC_HTTP_01_SecurityHeaders_ArePresent_AndCspHasNoUnsafeEval()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync("/Account/Login");

        response.Headers.TryGetValues("Content-Security-Policy", out var csp).Should().BeTrue();
        // 'wasm-unsafe-eval' (WebAssembly compilation only) is allowed; script eval is not.
        string.Join(';', csp!).Should().NotContain("'unsafe-eval'");
        response.Headers.Contains("X-Content-Type-Options").Should().BeTrue();
    }

    [Fact]
    public async Task SEC_AUTHN_01_Refresh_WithUnknownToken_IsUnauthorized()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = "synthetic-unknown-token" });

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task SEC_AUTHN_03_Logout_IsIdempotent_AndNeverLeaksState()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/logout", new { refreshToken = "synthetic-unknown-token" });

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }
}

/// <summary>Proves the integration-test guard (no connection is opened by these tests).</summary>
public sealed class LocalDbOnlyConnectionGuardTests
{
    [Theory]
    [InlineData("Server=192.0.2.10,1433;Database=API_HR_Node;Integrated Security=True")]
    [InlineData("Server=localhost\\SQLEXPRESS;Database=API_HR_Node;Integrated Security=True")]
    [InlineData(@"Server=(localdb)\MSSQLLocalDB;Database=API_HR_Node;Integrated Security=True")]
    public void Guard_RefusesEverythingButTheIsolatedLocalDbDatabase(string connectionString)
    {
        using var connection = new SqlConnection(connectionString);
        var guard = new LocalDbOnlyConnectionGuard();

        var act = () => guard.ConnectionOpening(connection, null!, default);

        act.Should().Throw<InvalidOperationException>();
        connection.State.Should().Be(System.Data.ConnectionState.Closed);
    }

    [Fact]
    public void Guard_AllowsTheIsolatedLocalDbDatabase()
    {
        using var connection = new SqlConnection($@"Server=(localdb)\MSSQLLocalDB;Database={IsolatedAppFactory.TestDatabase};Integrated Security=True");

        var act = () => new LocalDbOnlyConnectionGuard().ConnectionOpening(connection, null!, default);

        act.Should().NotThrow();
    }
}
