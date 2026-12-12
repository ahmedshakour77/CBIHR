using System.Net;
using System.Net.Http.Json;
using System.Text;
using API.HR.Node.Data;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace API.HR.Node.Tests;

/// <summary>
/// P0-Final (FC-10): concurrent leave submissions for the same employee must not both
/// succeed — the SERIALIZABLE overlap guard records at most one leave. Runs against the
/// approved isolated LocalDB test database (never production data).
/// </summary>
[Trait("Category", "Integration")]
[Collection("IsolatedAppCollection")]
public sealed class TransactionConcurrencyIntegrationTests : IAsyncLifetime
{
    private const string Header = API.HR.Node.Security.TestAuthenticationHandler.UserNameHeader;
    private readonly string _runId = Guid.NewGuid().ToString("N")[..8];
    private readonly IsolatedAppFactory _factory;
    private string _managerUser = string.Empty;
    private string _employeeId = string.Empty;

    public TransactionConcurrencyIntegrationTests(IsolatedAppFactory factory) => _factory = factory;

    public async Task InitializeAsync()
    {
        _managerUser = $"fcmgr_{_runId}";
        _employeeId = $"FC-CONC-{_runId}";

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        if (!db.Employees.Any(e => e.EmployeeID == _employeeId))
        {
            db.Employees.Add(new Employee { EmployeeID = _employeeId, Name = "FC Concurrency Employee" });
            await db.SaveChangesAsync();
        }

        if (await users.FindByNameAsync(_managerUser) is null)
        {
            var user = new ApplicationUser
            {
                UserName = _managerUser,
                Email = $"{_managerUser}@test.local",
                EmailConfirmed = true
            };
            var created = await users.CreateAsync(user, "TestPass#12345");
            created.Succeeded.Should().BeTrue();
            (await users.AddToRoleAsync(user, "HRManager")).Succeeded.Should().BeTrue();
        }
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Concurrent_overlapping_leave_submissions_record_exactly_one_leave()
    {
        // HRManager holds Leaves.Edit → direct administrative creation path.
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(Header, _managerUser);

        var payload = new StringContent(JsonContent(new
        {
            employeeNumber = _employeeId,
            startDate = "2027-03-01",
            endDate = "2027-03-10",
            daysCount = 10
        }), Encoding.UTF8, "application/json");

        // Fire both submissions truly concurrently — they must race on the overlap guard.
        var task1 = client.PostAsync("/api/leaves", payload);
        var task2 = client.PostAsync("/api/leaves",
            new StringContent(JsonContent(new
            {
                employeeNumber = _employeeId,
                startDate = "2027-03-05",
                endDate = "2027-03-15",
                daysCount = 11
            }), Encoding.UTF8, "application/json"));

        var responses = await Task.WhenAll(task1, task2);
        var statuses = responses.Select(r => r.StatusCode).OrderBy(s => s).ToList();

        statuses.Should().Contain(HttpStatusCode.Created, "exactly one submission may be recorded");
        statuses.Should().Contain(HttpStatusCode.Conflict, "the racing submission must be refused");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var employee = db.Employees.Single(e => e.EmployeeID == _employeeId);
        var activeLeaves = db.EmployeeLeaves.Count(l =>
            l.EmployeeId == employee.Id &&
            l.StartDate <= new DateOnly(2027, 3, 15) && l.EndDate >= new DateOnly(2027, 3, 1));
        activeLeaves.Should().Be(1, "concurrent submissions must not create overlapping leaves");
    }

    [Fact]
    public async Task Sequential_overlapping_leave_is_refused()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(Header, _managerUser);

        var first = await client.PostAsync("/api/leaves",
            new StringContent(JsonContent(new
            {
                employeeNumber = _employeeId,
                startDate = "2027-04-01",
                endDate = "2027-04-05",
                daysCount = 5
            }), Encoding.UTF8, "application/json"));
        first.StatusCode.Should().Be(HttpStatusCode.Created);

        var overlapping = await client.PostAsync("/api/leaves",
            new StringContent(JsonContent(new
            {
                employeeNumber = _employeeId,
                startDate = "2027-04-03",
                endDate = "2027-04-08",
                daysCount = 6
            }), Encoding.UTF8, "application/json"));
        overlapping.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    private static string JsonContent(object value) =>
        System.Text.Json.JsonSerializer.Serialize(value);
}
