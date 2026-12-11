using System.Security.Claims;

namespace API.HR.Node.Security;

/// <summary>
/// Resolves whether <paramref name="targetAdministrativeUnitId"/> is inside the
/// administrative subtree the caller is allowed to see. Only consulted when
/// <see cref="AdministrativeScopeOptions.EnableOrganizationalUnitScoping"/> is on.
/// </summary>
public interface IAdministrativeUnitScopeResolver
{
    Task<bool> IsUnitWithinScopeAsync(
        ClaimsPrincipal principal, string targetAdministrativeUnitId, CancellationToken cancellationToken = default);
}
