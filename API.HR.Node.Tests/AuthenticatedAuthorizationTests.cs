using System.Net;
using System.Net.Http.Headers;
using API.HR.Node.Data;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace API.HR.Node.Tests;

/// <summary>
/// P0-Final (FC-02): POSITIVE-PATH authorization verification with real authenticated
/// users through the complete pipeline. Unlike the metadata/negative tests, these seed
/// genuine users and employee records in the isolated LocalDB test database and send
/// requests authenticated by the test-only scheme; the database claims synchronizer
/// loads the real roles/permissions/employee link for each identity, so the access
/// decisions under test are the production ones.
///
/// Coverage: own-record access, horizontal escalation (employee → other employee),
/// vertical escalation (employee → admin-only endpoint), permission-based record access
/// (supervisor), deny-by-default for a permission-less account, unauthenticated denial,
/// and the sensitive civil-data endpoint (post FC-02 hardening).
/// </summary>
[Trait("Category", "Integration")]
[Collection("IsolatedAppCollection")]
public sealed class AuthenticatedAuthorizationTests : IAsyncLifetime
{
    private const string Header = API.HR.Node.Security.TestAuthenticationHandler.UserNameHeader;
    private readonly string _runId = Guid.NewGuid().ToString("N")[..8];

    private readonly IsolatedAppFactory _factory;

    private string _adminUser = string.Empty;
    private string _supervisorUser = string.Empty;
    private string _employeeUser = string.Empty;
    private string _noLinkUser = string.Empty;
    private string _formationManagerUser = string.Empty;
    private string _empSupervised = string.Empty;
    private string _empOther = string.Empty;

    public AuthenticatedAuthorizationTests(IsolatedAppFactory factory) => _factory = factory;

    public async Task InitializeAsync()
    {
        _adminUser = $"fcadmin_{_runId}";
        _supervisorUser = $"fcsuper_{_runId}";
        _employeeUser = $"fcemp_{_runId}";
        _noLinkUser = $"fcnolink_{_runId}";
        _formationManagerUser = $"fcfm_{_runId}";
        _empSupervised = $"FC-EMP-SUP-{_runId}";
        _empOther = $"FC-EMP-OTH-{_runId}";

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        if (!db.Employees.Any(e => e.EmployeeID == _empSupervised))
        {
            db.Employees.Add(new Employee { EmployeeID = _empSupervised, Name = "FC Supervised Employee", NationalId = "NAT-SUP-123456" });
        }
        if (!db.Employees.Any(e => e.EmployeeID == _empOther))
        {
            db.Employees.Add(new Employee { EmployeeID = _empOther, Name = "FC Other Employee", NationalId = "NAT-OTH-654321" });
        }
        await db.SaveChangesAsync();

        await CreateUserAsync(users, _adminUser, "Admin");
        await CreateUserAsync(users, _supervisorUser, "Supervisor", _empSupervised);
        await CreateUserAsync(users, _employeeUser, "Employee", _empOther);
        await CreateUserAsync(users, _noLinkUser, "Employee", employeeId: null);
        await CreateUserAsync(users, _formationManagerUser, "FormationManager", employeeId: null);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static async Task CreateUserAsync(
        UserManager<ApplicationUser> users, string userName, string role, string? employeeId = null)
    {
        var existing = await users.FindByNameAsync(userName);
        if (existing is not null)
        {
            return;
        }

        var user = new ApplicationUser
        {
            UserName = userName,
            Email = $"{userName}@test.local",
            EmailConfirmed = true,
            EmployeeID = employeeId
        };
        var result = await users.CreateAsync(user, "TestPass#12345");
        result.Succeeded.Should().BeTrue(string.Join("; ", result.Errors.Select(e => e.Description)));
        var roleResult = await users.AddToRoleAsync(user, role);
        roleResult.Succeeded.Should().BeTrue();
    }

    private HttpClient ClientFor(string userName)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(Header, userName);
        return client;
    }

    [Fact]
    public async Task Employee_reads_own_record()
    {
        using var client = ClientFor(_employeeUser); // linked to _empOther

        var response = await client.GetAsync($"/api/employees/{_empOther}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Employee_cannot_read_another_employees_record()
    {
        using var client = ClientFor(_employeeUser);

        var response = await client.GetAsync($"/api/employees/{_empSupervised}");

        // The endpoint masks the denial as 404 so record existence is not leaked.
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Supervisor_with_permission_reads_any_employee_record()
    {
        using var client = ClientFor(_supervisorUser);

        var response = await client.GetAsync($"/api/employees/{_empOther}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Unauthenticated_request_is_rejected()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync($"/api/employees/{_empOther}");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Authenticated_account_without_permissions_is_denied_by_default()
    {
        using var client = ClientFor(_noLinkUser); // Employee role, no employee link, no Employees.View

        var response = await client.GetAsync($"/api/employees/{_empOther}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound, "deny by default, with no existence leak");
    }

    [Fact]
    public async Task Vertical_escalation_employee_cannot_use_admin_only_import()
    {
        using var client = ClientFor(_employeeUser);
        using var content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");

        var response = await client.PostAsync("/api/employees/civil-data/import", content);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Civil_data_supervisor_with_employees_view_is_allowed()
    {
        using var client = ClientFor(_supervisorUser);

        var response = await client.GetAsync($"/api/employees/civil-data/{_empSupervised}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Civil_data_employee_without_permission_is_forbidden()
    {
        using var client = ClientFor(_employeeUser); // Employee role lacks Employees.View

        var response = await client.GetAsync($"/api/employees/civil-data/{_empSupervised}");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Civil_data_unauthenticated_is_rejected()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync($"/api/employees/civil-data/{_empSupervised}");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Admin_reads_sensitive_civil_data()
    {
        using var client = ClientFor(_adminUser);

        var response = await client.GetAsync($"/api/employees/civil-data/{_empOther}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ---- FC-03: field-level control — the national ID is masked on cross-record reads
    // unless the caller holds the dedicated NationalCards.View permission. ----

    [Fact]
    public async Task Civil_data_cross_read_by_formation_manager_is_masked()
    {
        using var client = ClientFor(_formationManagerUser); // Employees.View but NOT NationalCards.View

        var response = await client.GetAsync($"/api/employees/civil-data/{_empOther}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().NotContain("NAT-OTH-654321", "the national ID of another employee must be masked");
        body.Should().Contain("4321", "masking reveals only the last four characters");
    }

    [Fact]
    public async Task Civil_data_supervisor_with_national_cards_view_sees_full_id()
    {
        using var client = ClientFor(_supervisorUser); // Supervisor role holds NationalCards.View

        var response = await client.GetAsync($"/api/employees/civil-data/{_empOther}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("NAT-OTH-654321");
    }

    [Fact]
    public async Task Civil_data_own_record_is_never_masked()
    {
        using var client = ClientFor(_employeeUser); // own record = _empOther

        var response = await client.GetAsync($"/api/employees/civil-data/{_empOther}");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.Should().Contain("NAT-OTH-654321", "self-service mobile contract stays unmasked");
    }
}
