using API.HR.Node.Services.HonorBoard;
using API.HR.Node.Services.ProfilePhotos;
using Microsoft.AspNetCore.Mvc;

namespace API.HR.Node.Endpoints;

public static class HonorBoardEndpoints
{
    public static IEndpointRouteBuilder MapHonorBoardEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/honor-board")
            .WithTags("Honor Board")
            .RequireAuthorization();

        // Serves profile photos ONLY for employees published on the Honor Board
        // so all authenticated employees can view the Honor Board without exposing arbitrary employee photos.
        group.MapGet("/photo/{employeeId}", async (
            string employeeId,
            [FromServices] IHonorBoardService honorBoardService,
            [FromServices] IEmployeeProfilePhotoService photoService,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(employeeId) ||
                !await honorBoardService.IsHonoredAsync(employeeId, cancellationToken))
            {
                return Results.NotFound();
            }

            var ifNoneMatch = httpContext.Request.Headers.IfNoneMatch.FirstOrDefault();
            var ip = httpContext.Connection.RemoteIpAddress?.ToString();
            var ua = httpContext.Request.Headers.UserAgent.ToString();
            var result = await photoService.GetPhotoAsync(employeeId, thumbnail: true, ifNoneMatch, httpContext.User, ip, ua, cancellationToken);

            return result switch
            {
                PhotoServiceResult.NotModified => EmployeeProfilePhotoEndpoints.NotModified(httpContext),
                PhotoServiceResult.PhotoStreamData streamData => EmployeeProfilePhotoEndpoints.CreateFileStreamResult(httpContext, streamData),
                _ => Results.NotFound()
            };
        });

        return app;
    }
}
