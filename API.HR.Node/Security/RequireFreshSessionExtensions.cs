using API.HR.Node.Services.Security;
using Microsoft.Extensions.DependencyInjection;

namespace API.HR.Node.Security;

/// <summary>
/// P0-Final (FC-07): sensitive API operations (bulk imports, personal-data exports,
/// permission administration) must never act on a cached "session is active" answer.
/// Access tokens live 15 minutes and the per-request session check is cached for a few
/// seconds, so a session revoked a moment ago could otherwise keep mutating data for
/// the length of the cache window. This filter re-checks the session AUTHORITATIVELY
/// (direct database query, no cache) before the endpoint runs.
///
/// Only token-API identities (carrying the hr_sid session claim) are re-checked here;
/// cookie identities are covered by Identity's security-stamp validation interval.
/// Fail closed: any error during the check denies the request.
/// </summary>
public static class RequireFreshSessionExtensions
{
    public static RouteHandlerBuilder RequireFreshSession(this RouteHandlerBuilder builder) =>
        builder.AddEndpointFilter(FreshSessionEndpointFilter.Instance);

    public static RouteGroupBuilder RequireFreshSession(this RouteGroupBuilder builder) =>
        builder.AddEndpointFilter(FreshSessionEndpointFilter.Instance);
}

internal sealed class FreshSessionEndpointFilter : IEndpointFilter
{
    public static readonly FreshSessionEndpointFilter Instance = new();

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var httpContext = context.HttpContext;
        if (RefreshTokenService.GetSessionId(httpContext.User) is { } familyId)
        {
            var sessions = httpContext.RequestServices.GetRequiredService<IRefreshTokenService>();
            bool active;
            try
            {
                active = await sessions.IsSessionActiveUncachedAsync(familyId, httpContext.RequestAborted);
            }
            catch
            {
                active = false; // fail closed
            }

            if (!active)
            {
                return Results.Json(
                    new { message = "انتهت الجلسة أو أُلغيت. يرجى تسجيل الدخول من جديد." },
                    statusCode: StatusCodes.Status401Unauthorized);
            }
        }

        return await next(context);
    }
}
