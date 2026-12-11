using API.HR.Node.Contracts;
using API.HR.Node.Data;
using API.HR.Node.Security;
using API.HR.Node.Services.Audit;
using API.HR.Node.Services.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net.Mail;
using System.Security.Claims;

namespace API.HR.Node.Endpoints;

public static class AuthEndpoints
{
    private const string MicrosoftLoginProvider = "MicrosoftEntra";

    // ConfigurationManager caches OpenID Connect metadata and Microsoft signing keys,
    // and refreshes them when Microsoft rotates keys.
    private static readonly ConcurrentDictionary<string, ConfigurationManager<OpenIdConnectConfiguration>>
        MicrosoftConfigurationManagers = new(StringComparer.OrdinalIgnoreCase);

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/auth")
            .WithTags("Authentication")
            .RequireRateLimiting("auth-limit");

        group.MapPost("/login", Login)
            .AllowAnonymous();

        group.MapPost("/microsoft-login", MicrosoftLogin)
            .AllowAnonymous()
            .WithName("MicrosoftMobileLogin")
            .WithSummary("Validates a Microsoft Entra ID token and signs the employee into the HR API.");

        group.MapPost("/ad-login", ActiveDirectoryLogin)
            .AllowAnonymous()
            .WithName("ActiveDirectoryLogin")
            .WithSummary("Validates Active Directory domain credentials (aml.lan) and signs the employee into the HR API.");

        group.MapPost("/refresh", Refresh)
            .AllowAnonymous();

        // P0-04: session termination (one device / all devices).
        group.MapPost("/logout", Logout)
            .AllowAnonymous()
            .WithName("ApiLogout")
            .WithSummary("Revokes the session of the given refresh token and/or the calling access token.");

        group.MapPost("/logout-all", LogoutAll)
            .RequireAuthorization(AuthorizationPolicies.ApiBearer)
            .WithName("ApiLogoutAll")
            .WithSummary("Revokes every session of the current user on every device (global logout).");

        group.MapGet("/me", GetCurrentUserContext)
            .RequireAuthorization(AuthorizationPolicies.ApiBearer)
            .WithName("GetCurrentUserAuthContext")
            .WithSummary("Returns current user account context, linked employee ID, and assigned roles.");

        return endpoints;
    }

    private static async Task<IResult> GetCurrentUserContext(
        ClaimsPrincipal principal,
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var user = await userManager.GetUserAsync(principal);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var roles = await userManager.GetRolesAsync(user);
        var hasPhoto = !string.IsNullOrWhiteSpace(user.EmployeeID) &&
            await dbContext.EmployeeProfilePhotos.AnyAsync(p => p.EmployeeID == user.EmployeeID && p.IsActive, cancellationToken);

        var employee = !string.IsNullOrWhiteSpace(user.EmployeeID)
            ? await dbContext.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.EmployeeID == user.EmployeeID, cancellationToken)
            : null;

        var isAdmin = roles.Contains("Admin", StringComparer.OrdinalIgnoreCase) ||
                      roles.Contains("HR_Admin", StringComparer.OrdinalIgnoreCase) ||
                      roles.Contains("SuperAdmin", StringComparer.OrdinalIgnoreCase) ||
                      principal.IsInRole("Admin") || principal.IsInRole("HR_Admin");

        var permissions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var claim in principal.FindAll("permission"))
        {
            if (!string.IsNullOrWhiteSpace(claim.Value))
            {
                permissions.Add(claim.Value);
            }
        }
        if (isAdmin)
        {
            permissions.Add("VIEW_ALL_EMPLOYEES");
            permissions.Add("MANAGE_DOCUMENTS");
            permissions.Add("VERIFY_DOCUMENTS");
            permissions.Add("EXPORT_REPORTS");
        }

        return Results.Ok(new
        {
            userId = user.Id,
            userName = user.UserName,
            email = user.Email,
            phoneNumber = user.PhoneNumber,
            employeeId = user.EmployeeID,
            employeeID = user.EmployeeID,
            name = employee?.Name ?? user.UserName ?? "",
            roles = roles,
            isAdmin = isAdmin,
            permissions = permissions.ToList(),
            hasProfilePhoto = hasPhoto
        });
    }

    private static async Task<IResult> Login(
        LoginRequest request,
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        ApplicationDbContext dbContext,
        IAuditLogger auditLogger,
        ILoggerFactory loggerFactory,
        IOptionsMonitor<BearerTokenOptions> bearerTokenOptions,
        TimeProvider timeProvider,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger("AuthEndpoints");

        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Password))
        {
            return Results.BadRequest(new
            {
                message = "Email and password are required."
            });
        }

        var input = request.Email.Trim();
        var user = await userManager.FindByEmailAsync(input)
                ?? await userManager.FindByNameAsync(input);

        if (user is null)
        {
            return Results.Unauthorized();
        }

        var result = await signInManager.CheckPasswordSignInAsync(
            user,
            request.Password,
            lockoutOnFailure: true);

        var ipAddress = httpContext.Connection.RemoteIpAddress?.ToString();
        var userAgentInfo = GetDeviceUserAgentString(httpContext, request.DeviceInfo, request.DeviceModel, request.OperatingSystem, request.AppVersion, request.DeviceId);

        if (result.Succeeded)
        {
            // P0-04 (SEC-AUTHN-06): the employee-link check runs only AFTER the password is
            // verified; before, a distinct 403 for unlinked accounts revealed which user
            // names exist to anyone without the password (user enumeration).
            var userEmployeeService = httpContext.RequestServices.GetRequiredService<API.HR.Node.Services.Identity.IUserEmployeeService>();
            var linkResult = await userEmployeeService.ValidateOrRepairUserEmployeeLinkAsync(user, cancellationToken);
            if (!linkResult.IsValid)
            {
                logger.LogWarning("User {UserId} attempted login but is not linked to an employee record. Reason: {Reason}", user.Id, linkResult.FailureReason);

                return Results.Json(new
                {
                    message = linkResult.FailureReason ?? "هذا الحساب غير مرتبط بسجل موظف في نظام الموارد البشرية."
                }, statusCode: StatusCodes.Status403Forbidden);
            }

            var deviceCheckResult = await ValidateAndRegisterDeviceAsync(
                user,
                request.DeviceInfo,
                request.DeviceId,
                request.DeviceModel,
                request.OperatingSystem,
                request.AppVersion,
                ipAddress,
                dbContext,
                logger,
                cancellationToken);

            if (deviceCheckResult is not null)
            {
                await auditLogger.LogAsync(
                    action: "Login_DeviceMismatch_Blocked",
                    employeeID: user.EmployeeID!,
                    photoId: null,
                    success: false,
                    user: null,
                    ipAddress: ipAddress,
                    userAgent: userAgentInfo,
                    failureReason: "UnauthorizedDeviceAttempt",
                    cancellationToken: cancellationToken);

                return deviceCheckResult;
            }

            var principal = await signInManager.CreateUserPrincipalAsync(user);

            await auditLogger.LogAsync(
                action: "Login_Success",
                employeeID: user.EmployeeID,
                photoId: null,
                success: true,
                user: principal,
                ipAddress: ipAddress,
                userAgent: userAgentInfo,
                cancellationToken: cancellationToken);

            logger.LogInformation(
                "Login succeeded for user {UserId}, EmployeeID: {EmployeeID}, Device: {DeviceModel}, OS: {OperatingSystem}, AppVersion: {AppVersion}, IP: {IpAddress}",
                user.Id, user.EmployeeID, request.DeviceModel ?? "N/A", request.OperatingSystem ?? "N/A", request.AppVersion ?? "N/A", ipAddress ?? "N/A");

            return await CreateBearerTokenResultAsync(
                user,
                principal,
                userManager,
                dbContext,
                bearerTokenOptions,
                timeProvider,
                httpContext,
                ResolveDeviceId(request.DeviceInfo, request.DeviceId, request.DeviceModel),
                cancellationToken);
        }

        await auditLogger.LogAsync(
            action: "Login_Failed",
            employeeID: user.EmployeeID,
            photoId: null,
            success: false,
            user: null,
            ipAddress: ipAddress,
            userAgent: userAgentInfo,
            failureReason: result.IsLockedOut ? "AccountLocked" : (result.IsNotAllowed ? "NotAllowed" : "InvalidPassword"),
            cancellationToken: cancellationToken);

        if (result.IsLockedOut)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status423Locked,
                title: "Account is locked.");
        }

        if (result.IsNotAllowed)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Login is not allowed. Confirm the email first.");
        }

        if (result.RequiresTwoFactor)
        {
            return Results.BadRequest(new
            {
                message = "Two-factor authentication is required."
            });
        }

        return Results.Unauthorized();
    }

    /// <summary>
    /// P0-04: refresh with rotation. The presented token is consumed and a successor is
    /// issued in the same session; reuse of a consumed token revokes the session (replay
    /// detection). Response shape is unchanged for the mobile app
    /// (tokenType, accessToken, expiresIn, refreshToken).
    /// </summary>
    private static async Task<IResult> Refresh(
        RefreshRequest request,
        SignInManager<ApplicationUser> signInManager,
        IRefreshTokenService refreshTokens,
        IAuditLogger auditLogger,
        IOptionsMonitor<BearerTokenOptions> bearerTokenOptions,
        TimeProvider timeProvider,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return Results.BadRequest(new
            {
                message = "Refresh token is required."
            });
        }

        var ipAddress = httpContext.Connection.RemoteIpAddress?.ToString();
        var userAgent = httpContext.Request.Headers.UserAgent.ToString();
        var options = bearerTokenOptions.Get(IdentityConstants.BearerScheme);

        var rotation = await refreshTokens.RotateAsync(request.RefreshToken, ipAddress, cancellationToken);

        if (rotation.Outcome == RefreshOutcome.Invalid && rotation.FailureReason == "UnknownToken")
        {
            // Transition path: a token issued before server-side tracking (DataProtection
            // format, at most 7 days old) is accepted ONCE and exchanged for a tracked session.
            rotation = await ExchangeLegacyRefreshTokenAsync(request.RefreshToken, signInManager, refreshTokens, options, timeProvider, httpContext, cancellationToken);
        }

        if (rotation.Outcome != RefreshOutcome.Success || rotation.User is null || rotation.FamilyId is null)
        {
            await auditLogger.LogAsync(
                action: rotation.Outcome == RefreshOutcome.ReplayDetected ? "RefreshToken_ReplayDetected" : "RefreshToken_Rejected",
                employeeID: "UNKNOWN",
                photoId: null,
                success: false,
                user: null,
                ipAddress: ipAddress,
                userAgent: userAgent,
                failureReason: rotation.FailureReason ?? rotation.Outcome.ToString(),
                correlationId: rotation.FamilyId?.ToString(),
                cancellationToken: cancellationToken);

            return Results.Unauthorized();
        }

        var user = rotation.User;
        if (!await signInManager.CanSignInAsync(user))
        {
            await refreshTokens.RevokeFamilyAsync(rotation.FamilyId.Value, "SignInNotAllowed", cancellationToken);
            return Results.Unauthorized();
        }

        var principal = await signInManager.CreateUserPrincipalAsync(user);
        var accessToken = ProtectAccessToken(principal, rotation.FamilyId.Value, options, timeProvider);

        return Results.Ok(new
        {
            tokenType = "Bearer",
            accessToken,
            expiresIn = (long)options.BearerTokenExpiration.TotalSeconds,
            refreshToken = rotation.NewRefreshToken
        });
    }

    private static async Task<RefreshRotationResult> ExchangeLegacyRefreshTokenAsync(
        string presentedToken,
        SignInManager<ApplicationUser> signInManager,
        IRefreshTokenService refreshTokens,
        BearerTokenOptions options,
        TimeProvider timeProvider,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        AuthenticationTicket? ticket;
        try
        {
            ticket = options.RefreshTokenProtector.Unprotect(presentedToken);
        }
        catch
        {
            ticket = null;
        }

        if (ticket?.Properties?.ExpiresUtc is not { } expiresUtc ||
            timeProvider.GetUtcNow() >= expiresUtc ||
            await signInManager.ValidateSecurityStampAsync(ticket.Principal) is not { } user)
        {
            return new RefreshRotationResult(RefreshOutcome.Invalid, FailureReason: "UnknownToken");
        }

        var db = httpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
        var boundDeviceId = await db.UserDevices.AsNoTracking()
            .Where(d => d.UserId == user.Id && d.IsActive)
            .Select(d => d.DeviceId)
            .FirstOrDefaultAsync(cancellationToken);

        return await refreshTokens.ExchangeLegacyTokenAsync(
            user, presentedToken, boundDeviceId, httpContext.Connection.RemoteIpAddress?.ToString(), cancellationToken);
    }

    /// <summary>Issues a short-lived access token bound to session <paramref name="sessionId"/>.</summary>
    private static string ProtectAccessToken(
        ClaimsPrincipal principal,
        Guid sessionId,
        BearerTokenOptions options,
        TimeProvider timeProvider)
    {
        if (principal.Identity is ClaimsIdentity identity)
        {
            foreach (var existing in identity.FindAll(SessionClaimTypes.SessionId).ToList())
            {
                identity.RemoveClaim(existing);
            }
            identity.AddClaim(new Claim(SessionClaimTypes.SessionId, sessionId.ToString("D")));
        }

        var accessTicket = new AuthenticationTicket(principal, new AuthenticationProperties
        {
            ExpiresUtc = timeProvider.GetUtcNow().Add(options.BearerTokenExpiration)
        }, IdentityConstants.BearerScheme);

        return options.BearerTokenProtector.Protect(accessTicket);
    }

    /// <summary>P0-04: ends the session the given refresh token (or the calling access token) belongs to.</summary>
    private static async Task<IResult> Logout(
        LogoutRequest? request,
        ClaimsPrincipal principal,
        IRefreshTokenService refreshTokens,
        IAuditLogger auditLogger,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        // The route is anonymous (an expired access token must not block logout), so the
        // bearer token, when sent, is authenticated explicitly here.
        var bearer = await httpContext.AuthenticateAsync(IdentityConstants.BearerScheme);
        if (bearer.Succeeded && bearer.Principal is not null)
        {
            principal = bearer.Principal;
        }

        var revoked = false;
        if (!string.IsNullOrWhiteSpace(request?.RefreshToken))
        {
            revoked = await refreshTokens.RevokeByTokenAsync(request.RefreshToken, "Logout", cancellationToken);
        }

        if (RefreshTokenService.GetSessionId(principal) is { } sessionId)
        {
            revoked |= await refreshTokens.RevokeFamilyAsync(sessionId, "Logout", cancellationToken) > 0;
        }

        await auditLogger.LogAsync(
            action: "API_LOGOUT",
            employeeID: principal.FindFirst("employee_id")?.Value ?? "UNKNOWN",
            photoId: null,
            success: true,
            user: principal.Identity?.IsAuthenticated == true ? principal : null,
            ipAddress: httpContext.Connection.RemoteIpAddress?.ToString(),
            userAgent: httpContext.Request.Headers.UserAgent.ToString(),
            failureReason: revoked ? null : "NoActiveSession",
            cancellationToken: cancellationToken);

        // Always 204: the answer must not reveal whether a token existed.
        return Results.NoContent();
    }

    /// <summary>P0-04: global logout. Every session of the caller ends, cookies included.</summary>
    private static async Task<IResult> LogoutAll(
        ClaimsPrincipal principal,
        UserManager<ApplicationUser> userManager,
        IRefreshTokenService refreshTokens,
        IAuditLogger auditLogger,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var user = await userManager.GetUserAsync(principal);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var count = await refreshTokens.RevokeAllForUserAsync(user.Id, "GlobalLogout", cancellationToken);
        await userManager.UpdateSecurityStampAsync(user);

        await auditLogger.LogAsync(
            action: "API_LOGOUT_ALL",
            employeeID: user.EmployeeID ?? "UNKNOWN",
            photoId: null,
            success: true,
            user: principal,
            ipAddress: httpContext.Connection.RemoteIpAddress?.ToString(),
            userAgent: httpContext.Request.Headers.UserAgent.ToString(),
            correlationId: $"TokensRevoked: {count}",
            cancellationToken: cancellationToken);

        return Results.NoContent();
    }

    private static async Task<IResult> MicrosoftLogin(
        MicrosoftLoginRequest request,
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        ApplicationDbContext dbContext,
        IConfiguration configuration,
        IAuditLogger auditLogger,
        ILoggerFactory loggerFactory,
        IOptionsMonitor<BearerTokenOptions> bearerTokenOptions,
        TimeProvider timeProvider,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger("AuthEndpoints");

        // This endpoint authenticates with the Microsoft ID token.
        // AccessToken is intentionally NOT used as proof of identity here.
        if (string.IsNullOrWhiteSpace(request.IdToken))
        {
            return Results.BadRequest(new
            {
                message = "Microsoft ID token is required."
            });
        }

        var tenantId = GetRequiredConfigurationValue(
            configuration,
            "MicrosoftAuth:TenantId",
            "AzureAd:TenantId",
            "Authentication:Microsoft:TenantId");

        var clientId = GetRequiredConfigurationValue(
            configuration,
            "MicrosoftAuth:ClientId",
            "AzureAd:ClientId",
            "Authentication:Microsoft:ClientId");

        if (tenantId is null || clientId is null)
        {
            logger.LogCritical(
                "Microsoft authentication is not configured. TenantId configured: {HasTenantId}, ClientId configured: {HasClientId}",
                tenantId is not null,
                clientId is not null);

            return Results.Problem(
                statusCode: StatusCodes.Status500InternalServerError,
                title: "Microsoft authentication is not configured correctly.");
        }

        MicrosoftIdentity identity;

        try
        {
            identity = await ValidateMicrosoftIdTokenAsync(
                request.IdToken.Trim(),
                tenantId,
                clientId,
                cancellationToken);
        }
        catch (SecurityTokenException ex)
        {
            logger.LogWarning(ex, "Microsoft ID token validation failed.");

            return Results.Json(new
            {
                message = "Microsoft authentication failed. The ID token is invalid, expired, or was not issued for this application."
            }, statusCode: StatusCodes.Status401Unauthorized);
        }
        catch (Exception ex)
        {
            // Metadata/signing-key retrieval can fail because of a temporary Microsoft/network outage.
            logger.LogError(ex, "Microsoft identity metadata or signing keys could not be retrieved.");

            return Results.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Microsoft authentication service is temporarily unavailable.");
        }

        var providerKey = $"{identity.TenantId}:{identity.ObjectId}";

        // First use Microsoft's immutable identity (tenant + object id).
        // This avoids depending on a mutable email address for future logins.
        var user = await userManager.FindByLoginAsync(MicrosoftLoginProvider, providerKey);

        if (user is null)
        {
            var normalizedEmail = NormalizeEmail(identity.Email);

            if (normalizedEmail is null)
            {
                logger.LogWarning(
                    "Validated Microsoft identity {TenantId}/{ObjectId} has no usable email and is not yet linked to an HR user.",
                    identity.TenantId,
                    identity.ObjectId);

                return Results.Json(new
                {
                    message = "Microsoft authentication succeeded, but no usable employee email was supplied by Microsoft for first-time account linking."
                }, statusCode: StatusCodes.Status403Forbidden);
            }

            // Try an existing ASP.NET Identity user first.
            user = await userManager.FindByEmailAsync(normalizedEmail)
                ?? await userManager.FindByNameAsync(normalizedEmail);

            if (user is null)
            {
                // The employee email table is the allow-list for first-time provisioning.
                var employeeEmailRecord = await dbContext.EmployeeEmails
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        e => e.Email == normalizedEmail,
                        cancellationToken);

                if (employeeEmailRecord is not null)
                {
                    // Reuse an existing account for the employee if one already exists.
                    user = await userManager.Users
                        .FirstOrDefaultAsync(
                            u => u.EmployeeID == employeeEmailRecord.EmployeeID,
                            cancellationToken);

                    if (user is null)
                    {
                        user = new ApplicationUser
                        {
                            UserName = normalizedEmail,
                            Email = normalizedEmail,
                            EmailConfirmed = true,
                            EmployeeID = employeeEmailRecord.EmployeeID
                        };

                        var createResult = await userManager.CreateAsync(user);

                        if (!createResult.Succeeded)
                        {
                            // Handle a possible concurrent first-login race by trying to resolve
                            // the employee account once more before returning an error.
                            var concurrentlyCreatedUser = await userManager.Users
                                .FirstOrDefaultAsync(
                                    u => u.EmployeeID == employeeEmailRecord.EmployeeID,
                                    cancellationToken);

                            if (concurrentlyCreatedUser is not null)
                            {
                                user = concurrentlyCreatedUser;
                            }
                            else
                            {
                                logger.LogError(
                                    "Failed to auto-create user for employee {EmployeeID}: {Errors}",
                                    employeeEmailRecord.EmployeeID,
                                    string.Join(", ", createResult.Errors.Select(e => e.Code)));

                                return Results.Problem(
                                    statusCode: StatusCodes.Status500InternalServerError,
                                    title: "Could not provision user account for employee.");
                            }
                        }
                    }
                }
            }

            if (user is null)
            {
                return Results.Json(new
                {
                    message = "هذا الحساب غير مسجل في نظام الموارد البشرية."
                }, statusCode: StatusCodes.Status403Forbidden);
            }

            // Persist the stable Microsoft identity in AspNetUserLogins.
            // Future logins can now resolve by tid + oid even if the employee email changes.
            var existingMicrosoftUser = await userManager.FindByLoginAsync(
                MicrosoftLoginProvider,
                providerKey);

            if (existingMicrosoftUser is null)
            {
                var addLoginResult = await userManager.AddLoginAsync(
                    user,
                    new UserLoginInfo(
                        MicrosoftLoginProvider,
                        providerKey,
                        "Microsoft Entra ID"));

                if (!addLoginResult.Succeeded)
                {
                    // Check once more in case another concurrent request linked it first.
                    existingMicrosoftUser = await userManager.FindByLoginAsync(
                        MicrosoftLoginProvider,
                        providerKey);

                    if (existingMicrosoftUser is null || existingMicrosoftUser.Id != user.Id)
                    {
                        logger.LogError(
                            "Could not link Microsoft identity {TenantId}/{ObjectId} to HR user {UserId}: {Errors}",
                            identity.TenantId,
                            identity.ObjectId,
                            user.Id,
                            string.Join(", ", addLoginResult.Errors.Select(e => e.Code)));

                        return Results.Problem(
                            statusCode: StatusCodes.Status409Conflict,
                            title: "The Microsoft identity could not be linked to this HR account.");
                    }

                    user = existingMicrosoftUser;
                }
            }
            else if (existingMicrosoftUser.Id != user.Id)
            {
                logger.LogError(
                    "Microsoft identity {TenantId}/{ObjectId} is already linked to another HR user.",
                    identity.TenantId,
                    identity.ObjectId);

                // P0-04 (SEC-AUTHN-05): previously execution continued and signed in as the
                // e-mail-matched account. One Microsoft identity maps to exactly one HR account.
                return Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "The Microsoft identity is linked to a different HR account.");
            }
        }

        // Require human user to be linked to an existing Employee record (SystemAccounts exempted)
        var userEmployeeService = httpContext.RequestServices.GetRequiredService<API.HR.Node.Services.Identity.IUserEmployeeService>();
        var linkResult = await userEmployeeService.ValidateOrRepairUserEmployeeLinkAsync(user, cancellationToken);
        if (!linkResult.IsValid)
        {
            logger.LogWarning("User {UserId} attempted Microsoft login but is not linked to an employee record. Reason: {Reason}", user.Id, linkResult.FailureReason);

            return Results.Json(new
            {
                message = linkResult.FailureReason ?? "هذا الحساب غير مرتبط بسجل موظف في نظام الموارد البشرية."
            }, statusCode: StatusCodes.Status403Forbidden);
        }

        // Respect ASP.NET Identity account restrictions for Microsoft sign-in as well.
        if (await userManager.IsLockedOutAsync(user))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status423Locked,
                title: "Account is locked.");
        }

        if (!await signInManager.CanSignInAsync(user))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "Login is not allowed for this account.");
        }

        var principal = await signInManager.CreateUserPrincipalAsync(user);

        var ipAddress = httpContext.Connection.RemoteIpAddress?.ToString();
        var userAgentInfo = GetDeviceUserAgentString(httpContext, request.DeviceInfo, request.DeviceModel, request.OperatingSystem, request.AppVersion, request.DeviceId);

        var deviceCheckResult = await ValidateAndRegisterDeviceAsync(
            user,
            request.DeviceInfo,
            request.DeviceId,
            request.DeviceModel,
            request.OperatingSystem,
            request.AppVersion,
            ipAddress,
            dbContext,
            logger,
            cancellationToken);

        if (deviceCheckResult is not null)
        {
            await auditLogger.LogAsync(
                action: "MicrosoftLogin_DeviceMismatch_Blocked",
                employeeID: user.EmployeeID!,
                photoId: null,
                success: false,
                user: null,
                ipAddress: ipAddress,
                userAgent: userAgentInfo,
                failureReason: "UnauthorizedDeviceAttempt",
                cancellationToken: cancellationToken);

            return deviceCheckResult;
        }

        await auditLogger.LogAsync(
            action: "MicrosoftLogin_Success",
            employeeID: user.EmployeeID!,
            photoId: null,
            success: true,
            user: principal,
            ipAddress: ipAddress,
            userAgent: userAgentInfo,
            cancellationToken: cancellationToken);

        logger.LogInformation(
            "Microsoft login succeeded for user {UserId}, EmployeeID: {EmployeeID}, Device: {DeviceModel}, OS: {OperatingSystem}, AppVersion: {AppVersion}, IP: {IpAddress}",
            user.Id, user.EmployeeID, request.DeviceModel ?? "N/A", request.OperatingSystem ?? "N/A", request.AppVersion ?? "N/A", ipAddress ?? "N/A");

        return await CreateBearerTokenResultAsync(
            user,
            principal,
            userManager,
            dbContext,
            bearerTokenOptions,
            timeProvider,
            httpContext,
            ResolveDeviceId(request.DeviceInfo, request.DeviceId, request.DeviceModel),
            cancellationToken);
    }

    private static async Task<MicrosoftIdentity> ValidateMicrosoftIdTokenAsync(
        string idToken,
        string tenantId,
        string clientId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idToken))
        {
            throw new SecurityTokenException("ID token is empty.");
        }

        var configurationManager = MicrosoftConfigurationManagers.GetOrAdd(
            tenantId,
            static id =>
            {
                var metadataAddress =
                    $"https://login.microsoftonline.com/{Uri.EscapeDataString(id)}/v2.0/.well-known/openid-configuration";

                return new ConfigurationManager<OpenIdConnectConfiguration>(
                    metadataAddress,
                    new OpenIdConnectConfigurationRetriever());
            });

        var openIdConfiguration = await configurationManager
            .GetConfigurationAsync(cancellationToken);

        var v2Issuer = $"https://login.microsoftonline.com/{tenantId}/v2.0";
        var v1Issuer = $"https://sts.windows.net/{tenantId}/";

        var validationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKeys = openIdConfiguration.SigningKeys,
            RequireSignedTokens = true,

            ValidateIssuer = true,
            ValidIssuers = new[]
            {
                openIdConfiguration.Issuer,
                v2Issuer,
                v1Issuer
            },

            ValidateAudience = true,
            ValidAudience = clientId,
            RequireAudience = true,

            ValidateLifetime = true,
            RequireExpirationTime = true,
            ClockSkew = TimeSpan.FromMinutes(2),

            // Microsoft Entra ID currently signs these tokens with RSA SHA-256.
            ValidAlgorithms = new[] { SecurityAlgorithms.RsaSha256 }
        };

        var handler = new JwtSecurityTokenHandler
        {
            // Preserve original Microsoft claim names such as oid, tid and preferred_username.
            MapInboundClaims = false
        };

        var principal = handler.ValidateToken(
            idToken,
            validationParameters,
            out var validatedToken);

        if (validatedToken is not JwtSecurityToken jwtToken)
        {
            throw new SecurityTokenException("Validated token is not a JWT.");
        }

        // Defense in depth: ensure the cryptographically validated token belongs to
        // the configured tenant and contains Microsoft's stable user identifier.
        var tokenTenantId = principal.FindFirst("tid")?.Value;
        var objectId = principal.FindFirst("oid")?.Value;

        if (string.IsNullOrWhiteSpace(tokenTenantId) ||
            !string.Equals(tokenTenantId, tenantId, StringComparison.OrdinalIgnoreCase))
        {
            throw new SecurityTokenInvalidIssuerException("Token tenant does not match the configured tenant.");
        }

        if (!Guid.TryParse(tokenTenantId, out _) ||
            string.IsNullOrWhiteSpace(objectId) ||
            !Guid.TryParse(objectId, out _))
        {
            throw new SecurityTokenException("Token does not contain valid tid/oid identity claims.");
        }

        var email = ExtractEmail(principal);

        return new MicrosoftIdentity(
            tokenTenantId,
            objectId,
            email);
    }

    private static string? ExtractEmail(ClaimsPrincipal principal)
    {
        var candidates = new[]
        {
            principal.FindFirst("email")?.Value,
            principal.FindFirst("preferred_username")?.Value,
            principal.FindFirst("upn")?.Value,
            principal.FindFirst(ClaimTypes.Email)?.Value
        };

        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            var value = candidate.Trim();

            if (MailAddress.TryCreate(value, out var parsed) &&
                string.Equals(parsed.Address, value, StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }
        }

        return null;
    }

    private static string? NormalizeEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        var value = email.Trim();

        return MailAddress.TryCreate(value, out var parsed) &&
               string.Equals(parsed.Address, value, StringComparison.OrdinalIgnoreCase)
            ? value.ToLowerInvariant()
            : null;
    }

    private static string? GetRequiredConfigurationValue(
        IConfiguration configuration,
        params string[] keys)
    {
        foreach (var key in keys)
        {
            var value = configuration[key];
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }
        }

        return null;
    }

    private static string GetDeviceUserAgentString(
        HttpContext httpContext,
        MobileDeviceInfo? deviceInfo,
        string? deviceModel,
        string? operatingSystem,
        string? appVersion,
        string? deviceId)
    {
        var rawUserAgent = httpContext.Request.Headers.UserAgent.ToString();

        var details = new List<string>();

        if (deviceInfo is not null)
        {
            if (!string.IsNullOrWhiteSpace(deviceInfo.Platform)) details.Add($"Platform: {deviceInfo.Platform.Trim()}");
            if (!string.IsNullOrWhiteSpace(deviceInfo.DeviceName)) details.Add($"Name: {deviceInfo.DeviceName.Trim()}");
            if (!string.IsNullOrWhiteSpace(deviceInfo.Model ?? deviceModel)) details.Add($"Model: {(deviceInfo.Model ?? deviceModel)!.Trim()}");
            if (!string.IsNullOrWhiteSpace(deviceInfo.Manufacturer)) details.Add($"Mfr: {deviceInfo.Manufacturer.Trim()}");
            if (!string.IsNullOrWhiteSpace(deviceInfo.Brand)) details.Add($"Brand: {deviceInfo.Brand.Trim()}");
            if (!string.IsNullOrWhiteSpace(deviceInfo.OsVersion ?? operatingSystem)) details.Add($"OS: {(deviceInfo.OsVersion ?? operatingSystem)!.Trim()}");
            if (deviceInfo.SdkInt.HasValue) details.Add($"SDK: {deviceInfo.SdkInt}");
            if (!string.IsNullOrWhiteSpace(deviceInfo.BuildId)) details.Add($"Build: {deviceInfo.BuildId.Trim()}");
            if (deviceInfo.IsPhysicalDevice.HasValue) details.Add($"Physical: {deviceInfo.IsPhysicalDevice}");
            if (!string.IsNullOrWhiteSpace(deviceInfo.Hardware)) details.Add($"Hw: {deviceInfo.Hardware.Trim()}");
            if (!string.IsNullOrWhiteSpace(deviceInfo.VendorIdentifier)) details.Add($"VendorId: {deviceInfo.VendorIdentifier.Trim()}");
            if (!string.IsNullOrWhiteSpace(deviceInfo.MachineCode)) details.Add($"Machine: {deviceInfo.MachineCode.Trim()}");
            if (!string.IsNullOrWhiteSpace(deviceInfo.AppVersion ?? appVersion)) details.Add($"AppVer: {(deviceInfo.AppVersion ?? appVersion)!.Trim()}");
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(deviceModel)) details.Add($"Model: {deviceModel.Trim()}");
            if (!string.IsNullOrWhiteSpace(operatingSystem)) details.Add($"OS: {operatingSystem.Trim()}");
            if (!string.IsNullOrWhiteSpace(appVersion)) details.Add($"AppVer: {appVersion.Trim()}");
            if (!string.IsNullOrWhiteSpace(deviceId)) details.Add($"DeviceId: {deviceId.Trim()}");
        }

        var mobileContext = details.Count > 0
            ? $" [MobileDevice: {string.Join(", ", details)}]"
            : string.Empty;

        return string.IsNullOrWhiteSpace(rawUserAgent)
            ? $"MobileDevice{mobileContext}"
            : $"{rawUserAgent}{mobileContext}";
    }

    /// <summary>The stable device identifier a mobile login presents (same precedence as before).</summary>
    internal static string? ResolveDeviceId(MobileDeviceInfo? deviceInfo, string? deviceId, string? deviceModel)
    {
        var incoming = deviceInfo?.VendorIdentifier
            ?? deviceInfo?.BuildId
            ?? deviceId
            ?? (!string.IsNullOrWhiteSpace(deviceInfo?.Model ?? deviceModel) ? $"{deviceInfo?.Manufacturer ?? "Unknown"}_{deviceInfo?.Model ?? deviceModel}" : null);

        return string.IsNullOrWhiteSpace(incoming) ? null : incoming.Trim();
    }

    private static async Task<IResult?> ValidateAndRegisterDeviceAsync(
        ApplicationUser user,
        MobileDeviceInfo? deviceInfo,
        string? deviceId,
        string? deviceModel,
        string? operatingSystem,
        string? appVersion,
        string? ipAddress,
        ApplicationDbContext dbContext,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var cleanDeviceId = ResolveDeviceId(deviceInfo, deviceId, deviceModel);
        if (cleanDeviceId is null)
        {
            return null;
        }

        var activeDevice = await dbContext.UserDevices
            .FirstOrDefaultAsync(d => d.UserId == user.Id && d.IsActive, cancellationToken);

        if (activeDevice is null)
        {
            var newDevice = new UserDevice
            {
                UserId = user.Id,
                EmployeeID = user.EmployeeID!,
                DeviceId = cleanDeviceId,
                Platform = deviceInfo?.Platform ?? operatingSystem,
                DeviceModel = deviceInfo?.Model ?? deviceModel,
                Manufacturer = deviceInfo?.Manufacturer,
                OsVersion = deviceInfo?.OsVersion ?? operatingSystem,
                AppVersion = deviceInfo?.AppVersion ?? appVersion,
                IsActive = true,
                CreatedAt = DateTimeOffset.UtcNow,
                LastLoginAt = DateTimeOffset.UtcNow,
                LastIpAddress = ipAddress
            };

            dbContext.UserDevices.Add(newDevice);
            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // UX_UserDevices_UserId_Active: a concurrent first login bound a device first.
                // Accept only if it is this same device.
                dbContext.Entry(newDevice).State = EntityState.Detached;
                var winner = await dbContext.UserDevices.AsNoTracking()
                    .FirstOrDefaultAsync(d => d.UserId == user.Id && d.IsActive, cancellationToken);
                if (winner is null || !string.Equals(winner.DeviceId, cleanDeviceId, StringComparison.OrdinalIgnoreCase))
                {
                    return Results.Json(new
                    {
                        message = "عذراً، هذا الحساب مقترن بجهاز هاتف آخر. لا يُسمح بتسجيل الدخول إلا من الهاتف المعتمد فقط."
                    }, statusCode: StatusCodes.Status403Forbidden);
                }
                return null;
            }

            logger.LogInformation(
                "Primary mobile device '{DeviceId}' bound to employee '{EmployeeID}' (User: {UserId}).",
                cleanDeviceId, user.EmployeeID, user.Id);

            return null;
        }

        if (string.Equals(activeDevice.DeviceId, cleanDeviceId, StringComparison.OrdinalIgnoreCase))
        {
            activeDevice.LastLoginAt = DateTimeOffset.UtcNow;
            activeDevice.LastIpAddress = ipAddress;
            if (!string.IsNullOrWhiteSpace(appVersion)) activeDevice.AppVersion = appVersion;

            await dbContext.SaveChangesAsync(cancellationToken);
            return null;
        }

        logger.LogWarning(
            "Security Alert: Employee '{EmployeeID}' attempted login from unauthorized device '{IncomingDevice}'. Active bound device is '{BoundDevice}'.",
            user.EmployeeID, cleanDeviceId, activeDevice.DeviceId);

        return Results.Json(new
        {
            message = "عذراً، هذا الحساب مقترن بجهاز هاتف آخر. لا يُسمح بتسجيل الدخول إلا من الهاتف المعتمد فقط."
        }, statusCode: StatusCodes.Status403Forbidden);
    }

    private static async Task<IResult> CreateBearerTokenResultAsync(
        ApplicationUser user,
        ClaimsPrincipal principal,
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext dbContext,
        IOptionsMonitor<BearerTokenOptions> bearerTokenOptions,
        TimeProvider timeProvider,
        HttpContext httpContext,
        string? deviceId,
        CancellationToken cancellationToken)
    {
        var options = bearerTokenOptions.Get(IdentityConstants.BearerScheme);

        // P0-04: the refresh token is an opaque random value tracked server-side
        // (rotation, replay detection, revocation); the access token carries the session id.
        var refreshTokens = httpContext.RequestServices.GetRequiredService<IRefreshTokenService>();
        var session = await refreshTokens.IssueNewSessionAsync(
            user, deviceId, httpContext.Connection.RemoteIpAddress?.ToString(), cancellationToken);

        var accessToken = ProtectAccessToken(principal, session.FamilyId, options, timeProvider);
        var refreshToken = session.Token;

        var roles = await userManager.GetRolesAsync(user);
        var isAdmin = roles.Contains("Admin", StringComparer.OrdinalIgnoreCase) ||
                      roles.Contains("HR_Admin", StringComparer.OrdinalIgnoreCase) ||
                      roles.Contains("SuperAdmin", StringComparer.OrdinalIgnoreCase) ||
                      principal.IsInRole("Admin") || principal.IsInRole("HR_Admin");

        var permissions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var claim in principal.FindAll("permission"))
        {
            if (!string.IsNullOrWhiteSpace(claim.Value))
            {
                permissions.Add(claim.Value);
            }
        }
        if (isAdmin)
        {
            permissions.Add("VIEW_ALL_EMPLOYEES");
            permissions.Add("MANAGE_DOCUMENTS");
            permissions.Add("VERIFY_DOCUMENTS");
            permissions.Add("EXPORT_REPORTS");
        }

        var employee = !string.IsNullOrWhiteSpace(user.EmployeeID)
            ? await dbContext.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.EmployeeID == user.EmployeeID, cancellationToken)
            : null;

        return Results.Ok(new
        {
            tokenType = "Bearer",
            accessToken = accessToken,
            expiresIn = (long)options.BearerTokenExpiration.TotalSeconds,
            refreshToken = refreshToken,
            employeeID = user.EmployeeID ?? "",
            name = employee?.Name ?? user.UserName ?? "",
            roles = roles,
            isAdmin = isAdmin,
            permissions = permissions.ToList()
        });
    }

    private static async Task<IResult> ActiveDirectoryLogin(
        AdLoginRequest request,
        IActiveDirectoryAuthService adAuthService,
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        ApplicationDbContext dbContext,
        IAuditLogger auditLogger,
        ILoggerFactory loggerFactory,
        IOptionsMonitor<BearerTokenOptions> bearerTokenOptions,
        TimeProvider timeProvider,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        var logger = loggerFactory.CreateLogger("AuthEndpoints");
        var account = request.AccountName;

        if (string.IsNullOrWhiteSpace(account) || string.IsNullOrWhiteSpace(request.Password))
        {
            return Results.BadRequest(new
            {
                message = "اسم المستخدم وكلمة المرور مطلوبان للدخول عبر الدومين."
            });
        }

        var ipAddress = httpContext.Connection.RemoteIpAddress?.ToString();
        var userAgentInfo = GetDeviceUserAgentString(httpContext, request.DeviceInfo, request.DeviceModel, request.OperatingSystem, request.AppVersion, request.DeviceId);

        // 1. Validate Active Directory credentials
        if (!adAuthService.ValidateCredentials(account, request.Password, out var adUser) || adUser is null)
        {
            logger.LogWarning("[AD Login API] Invalid AD credentials for user '{Account}' from IP {Ip}", account, ipAddress);

            await auditLogger.LogAsync(
                action: "AdLogin_Failed_InvalidCredentials",
                employeeID: account,
                photoId: null,
                success: false,
                user: null,
                ipAddress: ipAddress,
                userAgent: userAgentInfo,
                failureReason: "InvalidAdCredentials",
                cancellationToken: cancellationToken);

            return Results.Json(new
            {
                message = "اسم المستخدم أو كلمة مرور الدومين (Active Directory) غير صحيحة."
            }, statusCode: StatusCodes.Status401Unauthorized);
        }

        // 2. Resolve employee record from EmployeeEmails
        var candidateEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            adUser.Email,
            $"{adUser.Username}@aml.lan"
        };
        if (account.Contains('@'))
        {
            candidateEmails.Add(account);
        }

        var candidateList = candidateEmails.Select(e => e.Trim().ToLower()).Distinct().ToList();
        var adUsername = adUser.Username.Trim();

        // P0-04 (SEC-AUTHN-04): technical / bootstrap accounts never sign in through the directory.
        if (SystemAccounts.IsTechnicalAccount(adUsername) || candidateList.Any(SystemAccounts.IsTechnicalAccount))
        {
            await auditLogger.LogAsync(
                action: "AdLogin_TechnicalAccountRefused",
                employeeID: adUsername,
                photoId: null,
                success: false,
                user: null,
                ipAddress: ipAddress,
                userAgent: userAgentInfo,
                failureReason: "TechnicalAccountViaDirectory",
                cancellationToken: cancellationToken);
            return Results.Json(new { message = "لا يُسمح بتسجيل دخول هذا الحساب عبر الدومين." }, statusCode: StatusCodes.Status403Forbidden);
        }

        // P0-04 (SEC-AUTHN-04): EXACT matching only. The former prefix match ("ali@" matched
        // any "ali@<any domain>" address, incl. another person's personal e-mail) could bind
        // a directory account to someone else's employee record.
        var emailMatches = await dbContext.EmployeeEmails
            .AsNoTracking()
            .Where(ee =>
                candidateList.Contains(ee.Email.Trim().ToLower())
                || ee.EmployeeID.Trim() == adUsername)
            .Take(10)
            .ToListAsync(cancellationToken);

        if (emailMatches.Select(e => e.EmployeeID.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
        {
            logger.LogWarning("[AD Login API] Directory user '{Username}' matches more than one employee record; refused.", adUsername);
            await auditLogger.LogAsync(
                action: "AdLogin_AmbiguousEmployeeMatch",
                employeeID: adUsername,
                photoId: null,
                success: false,
                user: null,
                ipAddress: ipAddress,
                userAgent: userAgentInfo,
                failureReason: "AmbiguousEmployeeMatch",
                cancellationToken: cancellationToken);
            return Results.Json(new { message = "تعذر تحديد سجل الموظف لهذا الحساب بشكل قاطع. يرجى مراجعة إدارة الموارد البشرية." }, statusCode: StatusCodes.Status409Conflict);
        }

        var empEmail = emailMatches.FirstOrDefault();

        if (empEmail is null)
        {
            logger.LogWarning("[AD Login API] User '{Username}' verified in AD but not found in EmployeeEmails.", adUser.Username);

            await auditLogger.LogAsync(
                action: "AdLogin_EmployeeRecordNotFound",
                employeeID: adUser.Username,
                photoId: null,
                success: false,
                user: null,
                ipAddress: ipAddress,
                userAgent: userAgentInfo,
                failureReason: "EmployeeEmailNotFound",
                cancellationToken: cancellationToken);

            return Results.Json(new
            {
                message = "هذا الحساب موثق في الدومين لكنه غير مقترن بسجل موظف في نظام الموارد البشرية."
            }, statusCode: StatusCodes.Status403Forbidden);
        }

        // Verify employee exists in Employees table
        var employee = await dbContext.Employees
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.EmployeeID == empEmail.EmployeeID, cancellationToken);

        if (employee is null)
        {
            logger.LogWarning("[AD Login API] EmployeeID '{EmployeeID}' not found in Employees table.", empEmail.EmployeeID);
            return Results.Json(new
            {
                message = "سجل الموظف غير موجود في قاعدة بيانات الموارد البشرية."
            }, statusCode: StatusCodes.Status403Forbidden);
        }

        // 3. Find or auto-provision ApplicationUser
        var user = await userManager.FindByNameAsync(adUser.Username)
                ?? await userManager.FindByEmailAsync(empEmail.Email)
                ?? await userManager.FindByNameAsync(empEmail.Email)
                ?? await userManager.FindByEmailAsync(adUser.Email)
                ?? await userManager.FindByNameAsync(adUser.Email);

        if (user is null)
        {
            user = new ApplicationUser
            {
                UserName = adUser.Username,
                Email = empEmail.Email,
                EmailConfirmed = true,
                EmployeeID = empEmail.EmployeeID
            };

            var createRes = await userManager.CreateAsync(user);
            if (!createRes.Succeeded)
            {
                logger.LogError("[AD Login API] Failed to auto-provision user '{Username}': {Errors}",
                    adUser.Username, string.Join(", ", createRes.Errors.Select(e => e.Code)));

                return Results.Problem(
                    statusCode: StatusCodes.Status500InternalServerError,
                    title: "فشل تهيئة حساب الموظف في النظام.");
            }

            await userManager.AddToRoleAsync(user, "Employee");
            logger.LogInformation("[AD Login API] Successfully auto-provisioned user '{Username}' (EmployeeID: {EmployeeID}) with role Employee.",
                adUser.Username, empEmail.EmployeeID);
        }
        else
        {
            // P0-04 (SEC-AUTHN-04): never re-point an existing account at a different employee
            // (horizontal privilege escalation). Only an unlinked account is linked here.
            if (!string.IsNullOrWhiteSpace(user.EmployeeID) &&
                !string.Equals(user.EmployeeID, empEmail.EmployeeID, StringComparison.OrdinalIgnoreCase))
            {
                logger.LogWarning("[AD Login API] Account {UserId} is linked to a different employee than the directory match; refused.", user.Id);
                await auditLogger.LogAsync(
                    action: "AdLogin_EmployeeLinkConflict",
                    employeeID: empEmail.EmployeeID,
                    photoId: null,
                    success: false,
                    user: null,
                    ipAddress: ipAddress,
                    userAgent: userAgentInfo,
                    failureReason: "ExistingAccountLinkedToAnotherEmployee",
                    cancellationToken: cancellationToken);
                return Results.Json(new { message = "هذا الحساب مرتبط بسجل موظف مختلف. يرجى مراجعة مدير النظام." }, statusCode: StatusCodes.Status409Conflict);
            }

            if (SystemAccounts.IsTechnicalAccount(user.UserName) || SystemAccounts.IsTechnicalAccount(user.Email))
            {
                return Results.Json(new { message = "لا يُسمح بتسجيل دخول هذا الحساب عبر الدومين." }, statusCode: StatusCodes.Status403Forbidden);
            }

            bool needsUpdate = false;
            if (string.IsNullOrWhiteSpace(user.EmployeeID))
            {
                user.EmployeeID = empEmail.EmployeeID;
                needsUpdate = true;
            }
            if (!string.Equals(user.Email, empEmail.Email, StringComparison.OrdinalIgnoreCase))
            {
                user.Email = empEmail.Email;
                needsUpdate = true;
            }
            if (needsUpdate)
            {
                await userManager.UpdateAsync(user);
            }
        }

        // 4. Respect ASP.NET Identity lockout
        if (await userManager.IsLockedOutAsync(user))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status423Locked,
                title: "الحساب مقفل في النظام بسبب محاولات دخول خاطئة متكررة.");
        }

        if (!await signInManager.CanSignInAsync(user))
        {
            return Results.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                title: "غير مسموح لهذا الحساب بتسجيل الدخول.");
        }

        // 5. Check and register mobile device
        var deviceCheckResult = await ValidateAndRegisterDeviceAsync(
            user,
            request.DeviceInfo,
            request.DeviceId,
            request.DeviceModel,
            request.OperatingSystem,
            request.AppVersion,
            ipAddress,
            dbContext,
            logger,
            cancellationToken);

        if (deviceCheckResult is not null)
        {
            await auditLogger.LogAsync(
                action: "AdLogin_DeviceMismatch_Blocked",
                employeeID: user.EmployeeID!,
                photoId: null,
                success: false,
                user: null,
                ipAddress: ipAddress,
                userAgent: userAgentInfo,
                failureReason: "UnauthorizedDeviceAttempt",
                cancellationToken: cancellationToken);

            return deviceCheckResult;
        }

        var principal = await signInManager.CreateUserPrincipalAsync(user);

        await auditLogger.LogAsync(
            action: "AdLogin_Success",
            employeeID: user.EmployeeID!,
            photoId: null,
            success: true,
            user: principal,
            ipAddress: ipAddress,
            userAgent: userAgentInfo,
            cancellationToken: cancellationToken);

        logger.LogInformation(
            "Active Directory login succeeded for user {UserId}, EmployeeID: {EmployeeID}, Device: {DeviceModel}, OS: {OperatingSystem}, IP: {IpAddress}",
            user.Id, user.EmployeeID, request.DeviceModel ?? "N/A", request.OperatingSystem ?? "N/A", ipAddress ?? "N/A");

        return await CreateBearerTokenResultAsync(
            user,
            principal,
            userManager,
            dbContext,
            bearerTokenOptions,
            timeProvider,
            httpContext,
            ResolveDeviceId(request.DeviceInfo, request.DeviceId, request.DeviceModel),
            cancellationToken);
    }

    private sealed record MicrosoftIdentity(
        string TenantId,
        string ObjectId,
        string? Email);
}
