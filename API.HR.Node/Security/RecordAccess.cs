using System.Security.Claims;
using Microsoft.Extensions.Options;

namespace API.HR.Node.Security;

/// <summary>
/// Record-level (object-level) authorization for employee-owned data
/// (P0-03: IDOR / BOLA protection). One rule everywhere:
/// a caller may act on an employee's record when it is their OWN record,
/// or when they hold the specific feature permission for that record type.
/// Coarse signals such as <see cref="StaffRoles.IsStaff"/> are never enough.
///
/// P0-Final (FC-02): this type is now a thin façade over the centralized
/// <see cref="AdministrativeScopeAuthorizationService"/> so endpoints keep a stable API
/// while the rule lives in exactly one place. The service instance is supplied from DI
/// at startup; when none was configured (isolated unit tests) a default engine with
/// organizational-unit scoping disabled is used.
/// </summary>
public static class RecordAccess
{
    public enum Outcome
    {
        /// <summary>Access granted; <see cref="Decision.TargetEmployeeId"/> is the record to use.</summary>
        Allowed,
        /// <summary>The caller asked for someone else's record without the permission.</summary>
        Forbidden,
        /// <summary>No target could be determined (caller not linked to an employee and none requested).</summary>
        Missing
    }

    public readonly record struct Decision(Outcome Outcome, string? TargetEmployeeId);

    private static readonly AdministrativeScopeAuthorizationService DefaultEngine =
        new(Microsoft.Extensions.Options.Options.Create(new AdministrativeScopeOptions()));

    private static AdministrativeScopeAuthorizationService? _engine;

    /// <summary>Wired once from Program.cs so the façade uses the configured policy.</summary>
    public static void Configure(AdministrativeScopeAuthorizationService engine) => _engine = engine;

    internal static AdministrativeScopeAuthorizationService Engine => _engine ?? DefaultEngine;

    /// <summary>
    /// True when <paramref name="targetEmployeeId"/> is the caller's own record,
    /// or the caller holds <paramref name="permission"/> (Admin holds all).
    /// </summary>
    public static bool CanAccessEmployee(
        ClaimsPrincipal? principal,
        string? currentEmployeeId,
        string? targetEmployeeId,
        string permission)
        => Engine.CanAccessEmployee(principal, currentEmployeeId, targetEmployeeId, permission);

    /// <summary>
    /// Resolves which employee a write targets. Without an explicit request the
    /// caller's own record is used. An explicit request for ANOTHER employee is
    /// honoured only with <paramref name="permission"/>; otherwise it is refused
    /// (never silently redirected, so a crafted body cannot corrupt the caller's
    /// own record either).
    /// </summary>
    public static Decision ResolveTarget(
        ClaimsPrincipal? principal,
        string? currentEmployeeId,
        string? requestedEmployeeId,
        string permission)
    {
        var decision = Engine.ResolveTarget(principal, currentEmployeeId, requestedEmployeeId, permission);
        var outcome = decision.Outcome switch
        {
            AdministrativeScopeOutcome.Allowed => Outcome.Allowed,
            AdministrativeScopeOutcome.Forbidden => Outcome.Forbidden,
            _ => Outcome.Missing
        };
        return new Decision(outcome, decision.TargetEmployeeId);
    }
}
