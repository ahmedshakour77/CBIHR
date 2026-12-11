using System.Security.Claims;
using API.HR.Node.Data;
using API.HR.Node.Data.OrganizationalHierarchy;
using API.HR.Node.Security;
using Microsoft.EntityFrameworkCore;

namespace API.HR.Node.Services.OrganizationalHierarchy;

/// <summary>
/// P0-Final (FC-02): default organizational-unit scope resolver. The caller's managed
/// subtree = every unit whose <c>ManagerEmployeeId</c> is the caller's employee id,
/// plus all of their descendants (closure table, depth >= 0). A target unit is in scope
/// when it appears in that subtree.
///
/// Only consulted when <see cref="AdministrativeScopeOptions.EnableOrganizationalUnitScoping"/>
/// is enabled — which requires the SEC-AUTHZ-15 institutional decision. Until then the
/// service is registered but inactive.
/// </summary>
public sealed class AdministrativeUnitScopeResolver(ApplicationDbContext db) : IAdministrativeUnitScopeResolver
{
    public async Task<bool> IsUnitWithinScopeAsync(
        ClaimsPrincipal principal, string targetAdministrativeUnitId, CancellationToken cancellationToken = default)
    {
        var callerEmployeeId = principal.FindFirstValue("employee_id");
        if (string.IsNullOrWhiteSpace(callerEmployeeId))
        {
            return false;
        }

        if (!int.TryParse(targetAdministrativeUnitId, out var targetUnitId))
        {
            return false;
        }

        var managedUnitIds = await db.AdministrativeUnits.AsNoTracking()
            .Where(u => u.ManagerEmployeeId == callerEmployeeId)
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);

        if (managedUnitIds.Count == 0)
        {
            return false;
        }

        // Closure table: AncestorId in the caller's managed units, any depth (0 = the unit itself).
        return await db.Set<AdministrativeUnitClosure>().AsNoTracking()
            .AnyAsync(c => managedUnitIds.Contains(c.AncestorId) && c.DescendantId == targetUnitId, cancellationToken);
    }
}
