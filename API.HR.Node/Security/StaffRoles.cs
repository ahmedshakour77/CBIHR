using System.Security.Claims;

namespace API.HR.Node.Security;

/// <summary>
/// The roles that may see other employees' records. Everyone else sees only
/// their own. One definition, so the API and the pages cannot drift apart.
/// </summary>
/// <remarks>
/// <see cref="IsStaff"/> is a coarse NAVIGATION signal (which menus to show).
/// It must never be the only gate on reading or changing another employee's
/// record: record-level checks require the specific feature permission
/// (e.g. <see cref="Permissions.PassportsEdit"/>) through
/// <see cref="PermissionResolver.HasPermission"/>.
/// </remarks>
public static class StaffRoles
{
    public const string Csv = "Admin,HRManager,FormationManager,Supervisor";

    public static readonly string[] All = ["Admin", "HRManager", "FormationManager", "Supervisor"];

    /// <summary>
    /// Permissions every employee holds for their OWN data (the default
    /// "Employee" package). Holding only these does not make a user staff.
    /// P0-03 / SEC-AUTHZ-01: previously ANY permission claim counted, and every
    /// employee is granted these, so every employee was treated as staff.
    /// </summary>
    public static readonly IReadOnlySet<string> SelfServicePermissions =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Permissions.DossierView,
            Permissions.MyFeedbackView,
            Permissions.MyFeedbackSubmit
        };

    public static bool IsStaff(ClaimsPrincipal? principal) =>
        principal != null && (
            All.Any(principal.IsInRole) ||
            principal.HasClaim(c => (c.Type == "permission" || c.Type == "Permission")
                                    && !string.IsNullOrWhiteSpace(c.Value)
                                    && !SelfServicePermissions.Contains(c.Value))
        );
}
