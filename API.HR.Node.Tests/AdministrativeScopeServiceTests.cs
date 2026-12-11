using System.Security.Claims;
using API.HR.Node.Security;
using FluentAssertions;

using Xunit;

namespace API.HR.Node.Tests;

/// <summary>
/// P0-Final (FC-02): unit verification of the centralized administrative-scope
/// authorization service across every role in the system, using synthetic identities.
/// No database, no network.
/// </summary>
public sealed class AdministrativeScopeServiceTests
{
    private const string EmpSelf = "EMP-SELF";
    private const string EmpOther = "EMP-OTHER";
    private const string Permission = Permissions.EmployeesView;

    private static ClaimsPrincipal Principal(params string[] roles)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "test-user") };
        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
    }

    private static ClaimsPrincipal PrincipalWithPermissions(string userName, params string[] permissions)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, userName) };
        claims.AddRange(permissions.Select(p => new Claim("permission", p)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
    }

    private static ClaimsPrincipal PrincipalRoleWithPermissions(string role, params string[] permissions)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, role), new(ClaimTypes.Role, role) };
        claims.AddRange(permissions.Select(p => new Claim("permission", p)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"));
    }

    private static AdministrativeScopeAuthorizationService Service(AdministrativeScopeOptions? options = null) =>
        new(global::Microsoft.Extensions.Options.Options.Create(options ?? new AdministrativeScopeOptions()));

    [Fact]
    public void Anonymous_is_denied_everywhere()
    {
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());
        var service = Service();

        service.CanAccessEmployee(anonymous, EmpSelf, EmpSelf, Permission).Should().BeFalse();
        service.CanAccessEmployee(anonymous, null, EmpOther, Permission).Should().BeFalse();
        service.ResolveTarget(anonymous, EmpSelf, null, Permission).Outcome
            .Should().Be(AdministrativeScopeOutcome.Missing);
    }

    [Fact]
    public void Every_role_can_read_its_own_record()
    {
        foreach (var role in new[] { "Employee", "Supervisor", "FormationManager", "HRManager", "Admin" })
        {
            Service().CanAccessEmployee(Principal(role), EmpSelf, EmpSelf, Permission).Should().BeTrue(role);
        }
    }

    [Fact]
    public void Plain_employee_cannot_read_another_employee_horizontal_escalation()
    {
        var service = Service();

        service.CanAccessEmployee(Principal("Employee"), EmpSelf, EmpOther, Permission).Should().BeFalse();
        var decision = service.ResolveTarget(Principal("Employee"), EmpSelf, EmpOther, Permission);
        decision.Outcome.Should().Be(AdministrativeScopeOutcome.Forbidden);
        decision.TargetEmployeeId.Should().BeNull("an unauthorized target is never returned");
    }

    [Fact]
    public void Supervisor_without_the_feature_permission_is_denied_vertical_escalation()
    {
        // A Supervisor-shaped identity that does NOT hold Employees.View must not pass.
        var supervisorNoPerm = PrincipalWithPermissions("sup", Permissions.DashboardView);
        Service().CanAccessEmployee(supervisorNoPerm, EmpSelf, EmpOther, Permission).Should().BeFalse();
    }

    [Fact]
    public void Holder_of_the_permission_may_read_other_records()
    {
        var supervisor = PrincipalWithPermissions("sup", Permissions.EmployeesView);
        Service().CanAccessEmployee(supervisor, EmpSelf, EmpOther, Permission).Should().BeTrue();
    }

    [Fact]
    public void Integration_account_has_no_implicit_record_access()
    {
        // svc.integration-style account: authenticated, but holding no employee permissions
        // and not linked to any employee record (EmployeeID is null for technical accounts).
        var integration = PrincipalWithPermissions("svc.integration");
        var service = Service();

        service.CanAccessEmployee(integration, currentEmployeeId: null, EmpOther, Permission).Should().BeFalse();
        service.CanAccessEmployee(integration, currentEmployeeId: null, EmpSelf, Permission).Should().BeFalse();
        service.ResolveTarget(integration, currentEmployeeId: null, requestedEmployeeId: null, Permission).Outcome
            .Should().Be(AdministrativeScopeOutcome.Missing);
    }

    [Fact]
    public void Admin_bypasses_via_full_permissions()
    {
        Service().CanAccessEmployee(Principal("Admin"), EmpSelf, EmpOther, Permission).Should().BeTrue();
    }

    [Fact]
    public void Edit_permission_implies_view_in_the_central_resolver()
    {
        var editor = PrincipalWithPermissions("x", Permissions.EmployeesEdit);
        editor.HasPermission(Permissions.EmployeesView).Should().BeTrue();
        editor.HasPermission(Permissions.EmployeesEdit).Should().BeTrue();
    }

    [Fact]
    public void ResolveTarget_defaults_to_own_record_and_never_redirects_forbidden_requests()
    {
        var service = Service();
        var employee = Principal("Employee");

        var own = service.ResolveTarget(employee, EmpSelf, requestedEmployeeId: null, Permission);
        own.Outcome.Should().Be(AdministrativeScopeOutcome.Allowed);
        own.TargetEmployeeId.Should().Be(EmpSelf);

        var explicitOther = service.ResolveTarget(employee, EmpSelf, EmpOther, Permission);
        explicitOther.Outcome.Should().Be(AdministrativeScopeOutcome.Forbidden);
    }

    [Fact]
    public async Task Scoped_access_denies_records_outside_the_managed_subtree()
    {
        var options = new AdministrativeScopeOptions { EnableOrganizationalUnitScoping = true };
        var resolver = new FakeUnitScopeResolver(withinScope: false);
        var service = new AdministrativeScopeAuthorizationService(
            global::Microsoft.Extensions.Options.Options.Create(options), resolver, logger: null);

        var supervisor = PrincipalWithPermissions("sup", Permissions.EmployeesView);
        var allowed = await service.CanAccessEmployeeScopedAsync(
            supervisor, EmpSelf, EmpOther, Permission, targetAdministrativeUnitId: "42");

        allowed.Should().BeFalse("the target unit is outside the caller's managed subtree");
        resolver.Consulted.Should().BeTrue();
    }

    [Fact]
    public async Task Scoped_access_allows_records_inside_the_managed_subtree()
    {
        var options = new AdministrativeScopeOptions { EnableOrganizationalUnitScoping = true };
        var service = new AdministrativeScopeAuthorizationService(
            global::Microsoft.Extensions.Options.Options.Create(options), new FakeUnitScopeResolver(withinScope: true), logger: null);

        var supervisor = PrincipalWithPermissions("sup", Permissions.EmployeesView);
        var allowed = await service.CanAccessEmployeeScopedAsync(
            supervisor, EmpSelf, EmpOther, Permission, targetAdministrativeUnitId: "42");

        allowed.Should().BeTrue();
    }

    [Fact]
    public async Task Scoped_access_fails_closed_when_target_unit_is_unknown()
    {
        var options = new AdministrativeScopeOptions { EnableOrganizationalUnitScoping = true };
        var resolver = new FakeUnitScopeResolver(withinScope: true);
        var service = new AdministrativeScopeAuthorizationService(
            global::Microsoft.Extensions.Options.Options.Create(options), resolver, logger: null);

        var supervisor = PrincipalWithPermissions("sup", Permissions.EmployeesView);
        var allowed = await service.CanAccessEmployeeScopedAsync(
            supervisor, EmpSelf, EmpOther, Permission, targetAdministrativeUnitId: null);

        allowed.Should().BeFalse("ambiguity denies — SEC-AUTHZ-15 decisions are never guessed");
        resolver.Consulted.Should().BeFalse("no scope lookup happens for an unknown unit");
    }

    [Fact]
    public async Task Scope_exempt_roles_bypass_the_unit_check()
    {
        var options = new AdministrativeScopeOptions { EnableOrganizationalUnitScoping = true };
        var resolver = new FakeUnitScopeResolver(withinScope: false);
        var service = new AdministrativeScopeAuthorizationService(
            global::Microsoft.Extensions.Options.Options.Create(options), resolver, logger: null);

        // The synced HRManager principal carries the Employees.View permission claim (the
        // role-to-permission expansion happens in the claims factory / synchronizer, not
        // in the resolver), plus the exempt HRManager role.
        var hrManager = PrincipalRoleWithPermissions("HRManager", Permissions.EmployeesView);
        (await service.CanAccessEmployeeScopedAsync(hrManager, EmpSelf, EmpOther, Permission, "42")).Should().BeTrue();
        resolver.Consulted.Should().BeFalse("exempt roles never hit the resolver");

        var crossUnit = PrincipalWithPermissions("fm", Permissions.EmployeesView, Permissions.AllFormationsView);
        (await service.CanAccessEmployeeScopedAsync(crossUnit, EmpSelf, EmpOther, Permission, "42")).Should().BeTrue();
    }

    [Fact]
    public async Task When_scoping_disabled_permission_alone_suffices()
    {
        var resolver = new FakeUnitScopeResolver(withinScope: false);
        var service = new AdministrativeScopeAuthorizationService(
            global::Microsoft.Extensions.Options.Options.Create(new AdministrativeScopeOptions()), resolver, logger: null);

        var supervisor = PrincipalWithPermissions("sup", Permissions.EmployeesView);
        (await service.CanAccessEmployeeScopedAsync(supervisor, EmpSelf, EmpOther, Permission, "42")).Should().BeTrue();
        resolver.Consulted.Should().BeFalse("the default (pre-SEC-AUTHZ-15) rule never consults unit scope");
    }

    private sealed class FakeUnitScopeResolver(bool withinScope) : IAdministrativeUnitScopeResolver
    {
        public bool Consulted { get; private set; }

        public Task<bool> IsUnitWithinScopeAsync(
            ClaimsPrincipal principal, string targetAdministrativeUnitId, CancellationToken cancellationToken = default)
        {
            Consulted = true;
            return Task.FromResult(withinScope);
        }
    }
}
