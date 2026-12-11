using System.Security.Claims;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace API.HR.Node.Security;

public enum AdministrativeScopeOutcome
{
    /// <summary>Access granted; <see cref="AdministrativeScopeDecision.TargetEmployeeId"/> is the record to use.</summary>
    Allowed,
    /// <summary>The caller asked for a record they may not access (horizontal/vertical escalation, IDOR/BOLA).</summary>
    Forbidden,
    /// <summary>No target could be determined (caller not linked to an employee and none requested).</summary>
    Missing
}

public readonly record struct AdministrativeScopeDecision(AdministrativeScopeOutcome Outcome, string? TargetEmployeeId);

/// <summary>
/// P0-Final (FC-02): the single, centralized authority for "may this principal touch
/// this employee's record". Endpoints and Razor components must use this service
/// instead of re-implementing own-record-or-permission checks (and instead of coarse
/// role checks such as IsStaff, which are navigation signals only).
///
/// Approved rule (deny by default, least privilege):
/// 1. Anonymous / unknown target → denied.
/// 2. The caller's OWN employee record → allowed (self-service).
/// 3. Any other record → allowed only with the specific feature permission for that
///    record type (Admin holds all permissions).
/// 4. When organizational-unit scoping is enabled (institutional decision SEC-AUTHZ-15),
///    a permitted non-exempt caller must also be inside the approved administrative
///    subtree — unknown targets are DENIED, not guessed.
///
/// Explicit requests for another employee's record are refused when not permitted;
/// they are never silently redirected to the caller's own record (anti-IDOR).
/// </summary>
public sealed class AdministrativeScopeAuthorizationService
{
    private readonly AdministrativeScopeOptions _options;
    private readonly IAdministrativeUnitScopeResolver? _unitScopeResolver;
    private readonly ILogger<AdministrativeScopeAuthorizationService>? _logger;

    public AdministrativeScopeAuthorizationService(
        IOptions<AdministrativeScopeOptions> options,
        IAdministrativeUnitScopeResolver? unitScopeResolver = null,
        ILogger<AdministrativeScopeAuthorizationService>? logger = null)
    {
        _options = options.Value;
        _unitScopeResolver = unitScopeResolver;
        _logger = logger;
    }

    /// <summary>
    /// True when <paramref name="targetEmployeeId"/> is the caller's own record, or the
    /// caller holds <paramref name="permission"/> (Admin holds all). This is the
    /// synchronous core of the rule; it never widens access.
    /// </summary>
    public bool CanAccessEmployee(
        ClaimsPrincipal? principal,
        string? currentEmployeeId,
        string? targetEmployeeId,
        string permission)
    {
        if (principal?.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(targetEmployeeId))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(currentEmployeeId) &&
            string.Equals(currentEmployeeId.Trim(), targetEmployeeId.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return PermissionResolver.HasPermission(principal, permission);
    }

    /// <summary>
    /// Resolves which employee a write targets. Without an explicit request the
    /// caller's own record is used. An explicit request for ANOTHER employee is
    /// honoured only with <paramref name="permission"/>; otherwise it is refused.
    /// </summary>
    public AdministrativeScopeDecision ResolveTarget(
        ClaimsPrincipal? principal,
        string? currentEmployeeId,
        string? requestedEmployeeId,
        string permission)
    {
        // Deny by default: without an authenticated identity there is no target to resolve.
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return new AdministrativeScopeDecision(AdministrativeScopeOutcome.Missing, null);
        }

        var requested = string.IsNullOrWhiteSpace(requestedEmployeeId) ? null : requestedEmployeeId.Trim();
        var current = string.IsNullOrWhiteSpace(currentEmployeeId) ? null : currentEmployeeId.Trim();

        if (requested is null)
        {
            return current is null
                ? new AdministrativeScopeDecision(AdministrativeScopeOutcome.Missing, null)
                : new AdministrativeScopeDecision(AdministrativeScopeOutcome.Allowed, current);
        }

        return CanAccessEmployee(principal, current, requested, permission)
            ? new AdministrativeScopeDecision(AdministrativeScopeOutcome.Allowed, requested)
            : new AdministrativeScopeDecision(AdministrativeScopeOutcome.Forbidden, null);
    }

    /// <summary>
    /// Permission check plus the optional organizational-unit scope. When scoping is
    /// enabled and the caller is not exempt, a record whose unit cannot be proven to be
    /// inside the caller's subtree is DENIED (fail closed on ambiguity).
    /// </summary>
    public async Task<bool> CanAccessEmployeeScopedAsync(
        ClaimsPrincipal? principal,
        string? currentEmployeeId,
        string? targetEmployeeId,
        string permission,
        string? targetAdministrativeUnitId,
        CancellationToken cancellationToken = default)
    {
        if (!CanAccessEmployee(principal, currentEmployeeId, targetEmployeeId, permission))
        {
            return false;
        }

        // Own record is always in scope.
        if (!string.IsNullOrWhiteSpace(currentEmployeeId) &&
            !string.IsNullOrWhiteSpace(targetEmployeeId) &&
            string.Equals(currentEmployeeId.Trim(), targetEmployeeId.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!_options.EnableOrganizationalUnitScoping || IsScopeExempt(principal))
        {
            return true;
        }

        if (_unitScopeResolver is null || string.IsNullOrWhiteSpace(targetAdministrativeUnitId))
        {
            LogAmbiguity(targetEmployeeId);
            return false;
        }

        var withinScope = await _unitScopeResolver.IsUnitWithinScopeAsync(principal, targetAdministrativeUnitId, cancellationToken);
        if (!withinScope)
        {
            _logger?.LogWarning(
                "Administrative scope denied: caller may not access employee {TargetEmployee} outside their managed units.",
                targetEmployeeId);
        }

        return withinScope;
    }

    private bool IsScopeExempt(ClaimsPrincipal principal)
    {
        if (principal.IsInRole("Admin") ||
            _options.ScopeExemptRoles.Any(r => principal.IsInRole(r)))
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(_options.CrossUnitPermission) &&
               PermissionResolver.HasPermission(principal, _options.CrossUnitPermission);
    }

    private void LogAmbiguity(string? targetEmployeeId)
    {
        // SEC-AUTHZ-15: scoping is enabled but the target's unit is unknown or no
        // resolver is available — deny and record the decision for institutional review.
        _logger?.LogWarning(
            "Administrative scope decision requires institutional approval (SEC-AUTHZ-15): " +
            "employee {TargetEmployee} has no resolvable administrative unit; access denied by default.",
            targetEmployeeId);
    }
}
