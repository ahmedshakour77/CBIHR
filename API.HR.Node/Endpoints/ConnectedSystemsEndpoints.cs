using API.HR.Node.Services.Audit;
using API.HR.Node.Services.Systems;
using Microsoft.AspNetCore.Mvc;

namespace API.HR.Node.Endpoints;

public static class ConnectedSystemsEndpoints
{
    public sealed record VerifySsoCodeRequest(string Code, string ClientId, string ClientSecret);

    public static IEndpointRouteBuilder MapConnectedSystemsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/systems")
            .WithTags("Connected Systems (Mini Apps)")
            .RequireAuthorization();

        group.MapGet("/", async (
            [FromServices] IConnectedSystemsService systemsService,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var items = await systemsService.GetVisibleForUserAsync(httpContext.User, cancellationToken);
            return Results.Ok(items.Select(x => new
            {
                x.Id,
                x.Key,
                x.NameAr,
                x.NameKu,
                x.Description,
                x.Category,
                x.LaunchMode,
                x.IconName,
                x.PassSsoCode
            }));
        });

        group.MapPost("/{key}/launch", async (
            string key,
            [FromServices] IConnectedSystemsService systemsService,
            [FromServices] IAuditLogger auditLogger,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var item = await systemsService.FindVisibleByKeyAsync(key, httpContext.User, cancellationToken);
            if (item is null)
            {
                return Results.NotFound(new { error = "النظام غير موجود أو غير مصرح لك بالوصول إليه." });
            }

            var launchUrl = systemsService.BuildLaunchUrl(item, httpContext.User);
            var empId = httpContext.User.FindFirst("employee_id")?.Value ?? httpContext.User.Identity?.Name ?? "User";
            var ip = httpContext.Connection.RemoteIpAddress?.ToString();
            var ua = httpContext.Request.Headers.UserAgent.ToString();

            try
            {
                await auditLogger.LogAsync(
                    "SYSTEM_MINIAPP_LAUNCH",
                    empId,
                    null,
                    true,
                    httpContext.User,
                    ip,
                    ua,
                    $"Launched connected system '{item.Key}' ({item.NameAr}).",
                    cancellationToken: cancellationToken);
            }
            catch { }

            return Results.Ok(new
            {
                item.Key,
                item.NameAr,
                item.LaunchMode,
                LaunchUrl = launchUrl
            });
        });

        // Server-to-server single-use SSO code exchange for external Mini Apps
        group.MapPost("/verify-code", (
            [FromBody] VerifySsoCodeRequest request,
            [FromServices] IConnectedSystemsService systemsService) =>
        {
            if (request is null ||
                !systemsService.TryConsumeLaunchCode(request.Code, request.ClientId, request.ClientSecret, out var payload) ||
                payload is null)
            {
                return Results.Unauthorized();
            }

            return Results.Ok(payload);
        })
        .AllowAnonymous()
        .DisableAntiforgery();

        return app;
    }
}
