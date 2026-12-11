namespace API.HR.Node.Security;

/// <summary>
/// P0-Final (FC-02): configuration for the centralized administrative-scope
/// authorization rules. The rules are configurable so the institution can align them
/// with the officially approved permissions without code changes.
///
/// Organizational-unit scoping is DISABLED by default: the exact rule for which
/// organizational units a manager may see is an institutional decision tracked as
/// SEC-AUTHZ-15 ("Requires Institutional Approval"). Until it is approved, record
/// access follows the existing approved rule (own record or explicit feature
/// permission) — ambiguous access is denied, never widened.
/// </summary>
public sealed class AdministrativeScopeOptions
{
    public const string SectionName = "Authorization:Scope";

    /// <summary>
    /// When true, staff holding a feature permission are additionally restricted to
    /// employees whose administrative unit is inside the caller's managed subtree.
    /// Never enable without the SEC-AUTHZ-15 institutional decision.
    /// </summary>
    public bool EnableOrganizationalUnitScoping { get; set; }

    /// <summary>
    /// Roles/permissions exempt from unit scoping (cross-unit view). Defaults preserve
    /// the approved behaviour for the roles that officially see all formations.
    /// </summary>
    public string[] ScopeExemptRoles { get; set; } = ["Admin", "HRManager"];

    /// <summary>Permission that grants cross-unit visibility (AllFormationsView).</summary>
    public string CrossUnitPermission { get; set; } = Permissions.AllFormationsView;
}
