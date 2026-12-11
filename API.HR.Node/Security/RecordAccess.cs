using System.Security.Claims;

namespace API.HR.Node.Security;

/// <summary>
/// Record-level (object-level) authorization for employee-owned data
/// (P0-03: IDOR / BOLA protection). One rule everywhere:
/// a caller may act on an employee's record when it is their OWN record,
/// or when they hold the specific feature permission for that record type.
/// Coarse signals such as <see cref="StaffRoles.IsStaff"/> are never enough.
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

    /// <summary>
    /// True when <paramref name="targetEmployeeId"/> is the caller's own record,
    /// or the caller holds <paramref name="permission"/> (Admin holds all).
    /// </summary>
    public static bool CanAccessEmployee(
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
        var requested = string.IsNullOrWhiteSpace(requestedEmployeeId) ? null : requestedEmployeeId.Trim();
        var current = string.IsNullOrWhiteSpace(currentEmployeeId) ? null : currentEmployeeId.Trim();

        if (requested is null)
        {
            return current is null
                ? new Decision(Outcome.Missing, null)
                : new Decision(Outcome.Allowed, current);
        }

        return CanAccessEmployee(principal, current, requested, permission)
            ? new Decision(Outcome.Allowed, requested)
            : new Decision(Outcome.Forbidden, null);
    }
}
