using API.HR.Node.Services.Logging;
using System.Security.Claims;
using API.HR.Node.Services.Audit;
using Microsoft.AspNetCore.Mvc;

namespace API.HR.Node.Endpoints;

public static class UserActivityEndpoints
{
    public static IEndpointRouteBuilder MapUserActivityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/activity")
            .WithTags("UserActivity")
            .RequireAuthorization();

        group.MapPost("/batch", RecordClientActivityBatch)
            .DisableAntiforgery();

        return endpoints;
    }

    private static IResult RecordClientActivityBatch(
        HttpContext context,
        [FromServices] IUserActivityService activityService,
        [FromBody] List<ClientActivityBatchItem>? items)
    {
        if (items is null || items.Count == 0 || context.User.Identity?.IsAuthenticated != true)
        {
            return Results.Ok(new { recorded = 0 });
        }

        var ip = context.Connection.RemoteIpAddress?.ToString();
        var ua = context.Request.Headers.UserAgent.ToString();
        var count = 0;

        foreach (var item in items.Take(40))
        {
            if (string.IsNullOrWhiteSpace(item.ActionTitle)) continue;

            // P0-09 (SEC-LOG-03): the browser may only report UI events. Auth and Security
            // events are written by the server alone, so a client cannot forge them
            // (e.g. a fake USER_LOGOUT) or pollute the security trail.
            var cat = item.Category switch
            {
                ActivityCategories.Navigation => ActivityCategories.Navigation,
                ActivityCategories.Dropdown => ActivityCategories.Dropdown,
                ActivityCategories.Search => ActivityCategories.Search,
                _ => ActivityCategories.Click
            };

            var clientCode = LogSanitizer.ForLog(item.ActionCode, 60) ?? "EVENT";
            var actionCode = clientCode.StartsWith("UI_", StringComparison.Ordinal) ? clientCode : "UI_" + clientCode;

            activityService.RecordFromPrincipal(
                principal: context.User,
                category: cat,
                actionCode: actionCode,
                actionTitle: item.ActionTitle,
                pagePath: item.PagePath,
                pageTitle: item.PageTitle,
                elementLabel: item.ElementLabel,
                // P0-05: defence in depth for older cached scripts: mask identifiers.
                valueText: LogSanitizer.RedactIdentifiers(item.ValueText),
                durationSeconds: item.DurationSeconds,
                sessionId: item.SessionId,
                ipAddress: ip,
                userAgent: ua,
                success: true);
            count++;
        }

        return Results.Ok(new { recorded = count });
    }
}

