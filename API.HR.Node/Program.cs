using API.HR.Node.Components;
using API.HR.Node.Components.Account;
using API.HR.Node.Data;
using API.HR.Node.Endpoints;
using API.HR.Node.Options;
using API.HR.Node.Security;
using API.HR.Node.Security.Database;
using API.HR.Node.Services.Audit;
using API.HR.Node.Services.Images;
using API.HR.Node.Services.ProfilePhotos;
using API.HR.Node.Services.Logging;
using API.HR.Node.Services.Security;
using API.HR.Node.Services;
using API.HR.Node.Services.Storage;
using API.HR.Node.Services.Workflows;
using API.HR.Node.Services.Localization;
using API.HR.Node.Services.OrganizationalHierarchy;
using API.HR.Node.Services.Notifications;
using API.HR.Node.Services.DesignSystem;
using API.HR.Node.Services.Pdf;
using API.HR.Node.Services.Feedback;
using API.HR.Node.Services.IdentityDocuments;
using API.HR.Node.Data.OrganizationalHierarchy;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using Fido2NetLib;
using QuestPDF.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;

// QuestPDF font resolution
QuestPDF.Settings.UseSystemFonts = true;
QuestPDF.Settings.ThrowOnMissingFontFamilies = false;

var builder = WebApplication.CreateBuilder(args);

// Client secrets live outside the project folder (dotnet user-secrets, or
// environment variables), never in appsettings.json. Development loads user
// secrets by default; this makes the same store available when the app runs
// under another environment name on this server.
if (!builder.Environment.IsDevelopment())
{
    builder.Configuration.AddUserSecrets<Program>(optional: true);

    // P0-02 (SEC-CFG-05): keep the standard precedence. Added last, user secrets would
    // override environment variables, so a deployment (or an isolated test run) that sets
    // ConnectionStrings__* through the environment could silently use a developer's
    // stored connection string instead. Environment variables and command-line arguments
    // are re-applied so they win again.
    builder.Configuration.AddEnvironmentVariables();
    builder.Configuration.AddCommandLine(args);
}

// P0-01 (LIC-01): the QuestPDF licence is a declared, auditable institutional decision,
// not a hard-coded default. The Community licence excludes some organisations (see
// Docs/Maturity/P0/P0_License_Compliance.md); outside Development the licence type MUST be
// set explicitly ("Licensing:QuestPdf" = Community | Professional | Enterprise).
{
    var declaredQuestPdfLicense = builder.Configuration["Licensing:QuestPdf"];
    if (string.IsNullOrWhiteSpace(declaredQuestPdfLicense))
    {
        if (!builder.Environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                "Licensing:QuestPdf is not configured. Set it to the licence the institution holds " +
                "(Community, Professional or Enterprise) after confirming eligibility; see P0_License_Compliance.md.");
        }

        declaredQuestPdfLicense = nameof(LicenseType.Community);
    }

    if (!Enum.TryParse<LicenseType>(declaredQuestPdfLicense, ignoreCase: true, out var questPdfLicense))
    {
        throw new InvalidOperationException($"Licensing:QuestPdf has an unsupported value '{declaredQuestPdfLicense}'.");
    }

    QuestPDF.Settings.License = questPdfLicense;
}

// Disable Kestrel Server header for security
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

// Configure Physical File Logger (logs/app-log-YYYY-MM-DD.log)
builder.Logging.AddFileLogger(options =>
{
    options.LogDirectory = Path.Combine(builder.Environment.ContentRootPath, "logs");
    options.FilePrefix = "app-log-";
});

// Configure Persistent Data Protection Keys (ensures Bearer tokens persist across restarts)
var keysFolder = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "DataProtection-Keys");
var dataProtection = builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysFolder))
    .SetApplicationName("API.HR.Node");

// These keys sign every login cookie and bearer token and encrypt the Canva
// token. Encrypt them at rest so a copied App_Data folder (backup, file share)
// cannot mint sessions. Machine scope: they still open if the app moves to a
// service account on this server, but not on any other machine.
if (OperatingSystem.IsWindows())
{
    dataProtection.ProtectKeysWithDpapi(protectToLocalMachine: true);
}

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddProblemDetails();
builder.Services.AddHttpClient();
// P0-Final (FC-05): the MicrosoftGraph named client was resolved but never configured —
// give it an explicit base address and the policy-driven timeout (no ambient defaults).
builder.Services.AddHttpClient("MicrosoftGraph")
    .ConfigureHttpClient((services, client) =>
    {
        var external = services.GetRequiredService<Microsoft.Extensions.Options.IOptions<ExternalServiceSecurityOptions>>().Value;
        client.BaseAddress = new Uri("https://graph.microsoft.com/v1.0/");
        client.Timeout = TimeSpan.FromSeconds(Math.Clamp(external.RequestTimeoutSeconds, 5, 120));
    });
builder.Services.Configure<ExternalServiceSecurityOptions>(
    builder.Configuration.GetSection(ExternalServiceSecurityOptions.SectionName));
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<ActionLoggingInterceptor>();

// Rate limiting for auth and sensitive APIs
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("auth-limit", opt =>
    {
        opt.PermitLimit = 10;
        opt.Window = TimeSpan.FromMinutes(1);
        opt.QueueLimit = 0;
    });

    // Basic auth checks a password hash on every request, on any endpoint, so it
    // needs its own per-IP budget: it stops password spraying across accounts and
    // keeps a flood of deliberately slow hash checks from pinning the CPU.
    options.GlobalLimiter = System.Threading.RateLimiting.PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        var client = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        // The sign-in form posts to a Razor component, not an API endpoint, so the
        // "auth-limit" policy never reached it. Each post checks a password (against
        // the directory first), so it gets a per-IP budget of its own. LoginThrottle
        // adds the per-account count inside the page.
        if (IsSignInPost(context))
        {
            return System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter("signin:" + client, _ =>
                new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
                {
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                });
        }

        var authorization = context.Request.Headers.Authorization.ToString();
        if (!authorization.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
        {
            return System.Threading.RateLimiting.RateLimitPartition.GetNoLimiter("other");
        }

        return System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter("basic:" + client, _ =>
            new System.Threading.RateLimiting.FixedWindowRateLimiterOptions
            {
                PermitLimit = 60,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });

    // A refused sign-in post goes back to the form with a message, not to a bare 429 page.
    options.OnRejected = (rejected, _) =>
    {
        if (IsSignInPost(rejected.HttpContext))
        {
            rejected.HttpContext.Response.Redirect("/Account/Login?throttled=1");
        }
        return ValueTask.CompletedTask;
    };

    static bool IsSignInPost(HttpContext context) =>
        HttpMethods.IsPost(context.Request.Method)
        && context.Request.Path.StartsWithSegments("/Account", StringComparison.OrdinalIgnoreCase)
        && (context.Request.Path.Value ?? "").Contains("/Login", StringComparison.OrdinalIgnoreCase);
});
builder.Services.AddSingleton<API.HR.Node.Services.Security.LoginThrottle>();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<IdentityRedirectManager>();
builder.Services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();

// Profile Photo Options & Core Services
builder.Services.Configure<ProfilePhotoOptions>(
    builder.Configuration.GetSection(ProfilePhotoOptions.SectionName));

builder.Services.AddSingleton<IFileStorageService, LocalFileStorageService>();
// Microsoft Defender when present (every Windows Server); fail-closed fallback scanner where it is not.
var defenderPath = DefenderFileMalwareScanner.FindEngine(builder.Configuration);
if (defenderPath is not null)
{
    var quarantine = Path.Combine(
        Path.GetTempPath(),
        "API.HR.Node", "ScanQuarantine");
    builder.Services.AddSingleton<IFileMalwareScanner>(sp => new DefenderFileMalwareScanner(
        defenderPath,
        quarantine,
        sp.GetRequiredService<ILogger<DefenderFileMalwareScanner>>(),
        sp.GetRequiredService<IHostEnvironment>(),
        sp.GetRequiredService<IConfiguration>()));
}
else
{
    builder.Services.AddSingleton<IFileMalwareScanner, NullFileMalwareScanner>();
}
builder.Services.AddSingleton<IImageProcessor, SkiaImageProcessor>();
// P0-08: one validated, scanned, re-encoded path for identity-document images.
builder.Services.AddScoped<IDocumentImageIntake, DocumentImageIntake>();
builder.Services.AddScoped<IAuditLogger, AuditLogger>();
builder.Services.AddSingleton<API.HR.Node.Services.Audit.UserActivityService>();
builder.Services.AddSingleton<API.HR.Node.Services.Audit.IUserActivityService>(sp => sp.GetRequiredService<API.HR.Node.Services.Audit.UserActivityService>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<API.HR.Node.Services.Audit.UserActivityService>());
builder.Services.AddSingleton<API.HR.Node.Services.Telegram.TelegramBirthdayBotService>();
builder.Services.AddSingleton<API.HR.Node.Services.Telegram.ITelegramBirthdayBotService>(sp => sp.GetRequiredService<API.HR.Node.Services.Telegram.TelegramBirthdayBotService>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<API.HR.Node.Services.Telegram.TelegramBirthdayBotService>());
builder.Services.AddScoped<API.HR.Node.Services.Identity.IUserEmployeeService, API.HR.Node.Services.Identity.UserEmployeeService>();
builder.Services.AddScoped<IEmployeeProfilePhotoService, EmployeeProfilePhotoService>();
builder.Services.AddSingleton<API.HR.Node.Services.ProfilePhotos.IUserAvatarService, API.HR.Node.Services.ProfilePhotos.UserAvatarService>();
builder.Services.AddScoped<IMicrosoftGraphService, MicrosoftGraphService>();
builder.Services.AddScoped<IPasskeyService, PasskeyService>();
builder.Services.AddScoped<IActiveDirectoryAuthService, ActiveDirectoryAuthService>();
builder.Services.AddSingleton<API.HR.Node.Services.Network.AmlConnectivityService>();
builder.Services.AddSingleton<API.HR.Node.Services.Network.IAmlConnectivityService>(sp => sp.GetRequiredService<API.HR.Node.Services.Network.AmlConnectivityService>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<API.HR.Node.Services.Network.AmlConnectivityService>());
builder.Services.AddScoped<ILanguageService, LanguageService>();
builder.Services.AddScoped<IToastService, ToastService>();
builder.Services.AddScoped<API.HR.Node.Services.Employees.HomeDashboardViewState>();
builder.Services.AddSingleton<API.HR.Node.Services.Dashboard.WorkforceSnapshotService>();
builder.Services.AddScoped<IUserPreferenceService, UserPreferenceService>();
builder.Services.AddScoped<IOrganizationalHierarchyService, OrganizationalHierarchyService>();
builder.Services.AddScoped<IJobHierarchyService, JobHierarchyService>();
builder.Services.AddScoped<API.HR.Node.Services.OrganizationalHierarchy.IFormationKpiService, API.HR.Node.Services.OrganizationalHierarchy.FormationKpiService>();
builder.Services.AddScoped<IEmployeeDossierPdfService, EmployeeDossierPdfService>();
builder.Services.AddScoped<API.HR.Node.Services.Import.IExcelImportService, API.HR.Node.Services.Import.ExcelImportService>();
builder.Services.AddScoped<API.HR.Node.Services.Salary.ISalaryScaleService, API.HR.Node.Services.Salary.SalaryScaleService>();
builder.Services.AddScoped<API.HR.Node.Services.Salary.IFormationPayrollService, API.HR.Node.Services.Salary.FormationPayrollService>();
builder.Services.AddScoped<API.HR.Node.Services.Allowances.IEmployeeAllowanceService, API.HR.Node.Services.Allowances.EmployeeAllowanceService>();
builder.Services.AddScoped<API.HR.Node.Services.Financial.IEmployeeFinancialService, API.HR.Node.Services.Financial.EmployeeFinancialService>();
builder.Services.AddScoped<API.HR.Node.Services.Employees.IEmployeeLifecycleService, API.HR.Node.Services.Employees.EmployeeLifecycleService>();
builder.Services.AddScoped<API.HR.Node.Services.Employees.IEmployeeVehicleService, API.HR.Node.Services.Employees.EmployeeVehicleService>();
builder.Services.AddScoped<IEmployeeFeedbackService, EmployeeFeedbackService>();
builder.Services.AddScoped<INationalCardService, NationalCardService>();
builder.Services.AddScoped<IPassportReaderService, PassportReaderService>();
builder.Services.AddScoped<IFeedbackModalState, FeedbackModalState>();
builder.Services.AddSingleton<API.HR.Node.Services.Features.ISystemFeatureService, API.HR.Node.Services.Features.SystemFeatureService>();
builder.Services.AddSingleton<API.HR.Node.Services.HonorBoard.IHonorBoardService, API.HR.Node.Services.HonorBoard.HonorBoardService>();
builder.Services.AddSingleton<API.HR.Node.Services.Systems.IConnectedSystemsService, API.HR.Node.Services.Systems.ConnectedSystemsService>();
builder.Services.AddMemoryCache();
builder.Services.Configure<API.HR.Node.Services.Canva.CanvaOptions>(
    builder.Configuration.GetSection(API.HR.Node.Services.Canva.CanvaOptions.SectionName));
builder.Services.AddHttpClient<API.HR.Node.Services.Canva.ICanvaService, API.HR.Node.Services.Canva.CanvaService>();
builder.Services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
builder.Services.AddScoped<IClaimsTransformation, DatabaseClaimsTransformation>();
builder.Services.AddScoped<IUserClaimsPrincipalFactory<ApplicationUser>, ApplicationUserClaimsPrincipalFactory>();

// P0-Final (FC-02): centralized administrative-scope authorization. One service decides
// record-level access (own record or feature permission, deny by default); the
// organizational-unit scope resolver is only consulted when the institution enables
// Authorization:Scope:EnableOrganizationalUnitScoping (decision SEC-AUTHZ-15).
builder.Services.Configure<AdministrativeScopeOptions>(
    builder.Configuration.GetSection(AdministrativeScopeOptions.SectionName));
builder.Services.AddScoped<AdministrativeUnitScopeResolver>();
builder.Services.AddScoped<AdministrativeScopeAuthorizationService>(services =>
    new AdministrativeScopeAuthorizationService(
        services.GetRequiredService<Microsoft.Extensions.Options.IOptions<AdministrativeScopeOptions>>(),
        services.GetRequiredService<AdministrativeUnitScopeResolver>(),
        services.GetRequiredService<ILogger<AdministrativeScopeAuthorizationService>>()));

// The RecordAccess façade uses the same configured options. (The static façade only
// exposes the synchronous rule, which never consults the unit resolver; endpoints that
// need the organizational-unit scope resolve the scoped service from DI.)
RecordAccess.Configure(new AdministrativeScopeAuthorizationService(
    Microsoft.Extensions.Options.Options.Create(
        builder.Configuration.GetSection(AdministrativeScopeOptions.SectionName).Get<AdministrativeScopeOptions>()
        ?? new AdministrativeScopeOptions()),
    unitScopeResolver: null,
    logger: null));
// P0-07 (SEC-HTTP-01): X-Forwarded-* is honoured ONLY from trusted proxies. Previously the
// trusted lists were cleared, so any client could spoof its IP (defeating per-IP rate
// limits and audit IPs), the scheme, and the Host used to build verification links.
// Default: loopback only (IIS / local reverse proxy / local tunnel). Remote proxies must be
// listed in ReverseProxy:KnownProxies (IPs) or ReverseProxy:KnownNetworks (CIDR).
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    options.ForwardLimit = builder.Configuration.GetValue<int?>("ReverseProxy:ForwardLimit") ?? 1;

    foreach (var proxy in builder.Configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [])
    {
        if (System.Net.IPAddress.TryParse(proxy, out var address))
        {
            options.KnownProxies.Add(address);
        }
    }

    foreach (var network in builder.Configuration.GetSection("ReverseProxy:KnownNetworks").Get<string[]>() ?? [])
    {
        if (System.Net.IPNetwork.TryParse(network, out var parsed))
        {
            options.KnownIPNetworks.Add(parsed);
        }
    }

    // A forwarded Host must still be one of ours (host-header injection protection).
    var allowedHosts = (builder.Configuration["AllowedHosts"] ?? string.Empty)
        .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Where(h => h != "*")
        .ToList();
    if (allowedHosts.Count > 0)
    {
        options.AllowedHosts = allowedHosts;
    }
});

// P0-07 (SEC-HTTP-02): cookies are HttpOnly, Secure (outside Development) and SameSite=Lax.
// "Unspecified" left cross-site requests carrying the session cookie in some browsers (CSRF).
var cookieSecurePolicy = builder.Environment.IsDevelopment()
    ? CookieSecurePolicy.SameAsRequest
    : CookieSecurePolicy.Always;

builder.Services.Configure<CookiePolicyOptions>(options =>
{
    options.MinimumSameSitePolicy = SameSiteMode.Lax;
    options.HttpOnly = Microsoft.AspNetCore.CookiePolicy.HttpOnlyPolicy.Always;
    options.Secure = cookieSecurePolicy;
});
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "RequestVerificationToken";
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = cookieSecurePolicy;
    options.Cookie.HttpOnly = true;
});

// P0-07: explicit request size ceilings (were implicit framework defaults).
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = builder.Configuration.GetValue<long?>("Security:MaxRequestBodyBytes") ?? 30L * 1024 * 1024;
    options.Limits.MaxRequestHeadersTotalSize = 64 * 1024;
});
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = builder.Configuration.GetValue<long?>("Security:MaxMultipartBodyBytes") ?? 25L * 1024 * 1024;
    options.ValueCountLimit = 2048;
});
builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = false; // internal *.aml.lan hosts are not all HTTPS-only
});

// General Workflow Engine DI Registrations
builder.Services.AddScoped<IWorkflowAssignmentResolver, WorkflowAssignmentResolver>();
builder.Services.AddSingleton<IWorkflowConditionEvaluator, WorkflowConditionEvaluator>();
builder.Services.AddScoped<IWorkflowTimelineService, WorkflowTimelineService>();
builder.Services.AddScoped<IWorkflowAuthorizationService, WorkflowAuthorizationService>();
builder.Services.AddScoped<IWorkflowActionHandler, AppreciationLetterWorkflowHandler>();
builder.Services.AddScoped<IWorkflowActionHandler, WorkContinuationWorkflowHandler>();
builder.Services.AddScoped<INotificationService, NotificationService>();
builder.Services.AddScoped<IWorkflowEngine, WorkflowEngine>();

// Passkey Server-Side Challenge Store & 2-Minute Admin Magic Login Store
// P0-04: server-side refresh token sessions (rotation, replay detection, revocation).
builder.Services.AddOptions<ApiSessionOptions>()
    .Bind(builder.Configuration.GetSection(ApiSessionOptions.SectionName))
    .Validate(o => o.IsValid(out _), "Authentication:Sessions is invalid (lifetimes must be positive, absolute >= idle, absolute <= 90 days).")
    .ValidateOnStart();
builder.Services.AddScoped<IRefreshTokenService, RefreshTokenService>();
builder.Services.AddHostedService<RefreshTokenMaintenanceService>();

builder.Services.AddSingleton<IPasskeyChallengeStore, PasskeyChallengeStore>();
builder.Services.AddSingleton<IMagicLoginService, MagicLoginService>();

// FIDO2 / WebAuthn Passkeys Configuration
var isDevEnvironment = builder.Environment.IsDevelopment();
var fidoServerDomain = builder.Configuration["Fido2:ServerDomain"] ?? "portal.aml.lan";
var fidoServerName = builder.Configuration["Fido2:ServerName"] ?? "API.HR.Node Passkeys";

var allowedFidoOrigins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

if (isDevEnvironment)
{
    allowedFidoOrigins.Add("https://localhost:7266");
    allowedFidoOrigins.Add("http://localhost:5058");
    allowedFidoOrigins.Add("https://localhost:5058");
    allowedFidoOrigins.Add("https://localhost");
    allowedFidoOrigins.Add("http://localhost");
    allowedFidoOrigins.Add("https://127.0.0.1:7266");
    allowedFidoOrigins.Add("http://127.0.0.1:5058");
    allowedFidoOrigins.Add("https://127.0.0.1:5058");
    allowedFidoOrigins.Add("http://127.0.0.1");
    allowedFidoOrigins.Add("https://127.0.0.1");
    allowedFidoOrigins.Add("android:apk-key-hash:g19ckDQXRW8bvU93OuYGM1-SFSdIhhncew9p6l3NUBM");
}
else
{
    // Production Mode: Strict enterprise HTTPS origins only, static domain, NO http, NO localhost, NO 127.0.0.1
    var configuredOrigins = builder.Configuration.GetSection("Fido2:Origins").Get<string[]>();
    if (configuredOrigins != null && configuredOrigins.Length > 0)
    {
        foreach (var o in configuredOrigins.Where(o => o.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || o.StartsWith("android:", StringComparison.OrdinalIgnoreCase)))
        {
            allowedFidoOrigins.Add(o);
        }
    }
    allowedFidoOrigins.Add("https://portal.aml.lan");
    allowedFidoOrigins.Add("https://apihr.iraqservice.uk");
    allowedFidoOrigins.Add("android:apk-key-hash:g19ckDQXRW8bvU93OuYGM1-SFSdIhhncew9p6l3NUBM");
}

var fido2Config = new Fido2Configuration
{
    ServerDomain = fidoServerDomain,
    ServerName = fidoServerName,
    Origins = allowedFidoOrigins,
    TimestampDriftTolerance = 300000
};
builder.Services.AddSingleton(fido2Config);

builder.Services.AddScoped<IFido2>(sp =>
{
    var baseConfig = sp.GetRequiredService<Fido2Configuration>();
    var httpContextAccessor = sp.GetService<IHttpContextAccessor>();
    var httpContext = httpContextAccessor?.HttpContext;

    string domain = baseConfig.ServerDomain ?? "portal.aml.lan";
    var origins = baseConfig.Origins != null
        ? new HashSet<string>(baseConfig.Origins, StringComparer.OrdinalIgnoreCase)
        : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    // Dynamic Host and local schemes are permitted exclusively in Development
    if (isDevEnvironment && httpContext != null)
    {
        var reqHost = httpContext.Request.Host.Host;
        if (!string.IsNullOrEmpty(reqHost))
        {
            if (string.Equals(reqHost, "127.0.0.1", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(reqHost, "localhost", StringComparison.OrdinalIgnoreCase))
            {
                domain = "localhost";
            }
            origins.Add($"{httpContext.Request.Scheme}://{httpContext.Request.Host.Value}");
        }
    }

    return new Fido2(new Fido2Configuration
    {
        ServerDomain = domain,
        ServerName = baseConfig.ServerName ?? "API.HR.Node Passkeys",
        Origins = origins,
        TimestampDriftTolerance = baseConfig.TimestampDriftTolerance
    });
});

var authentication = builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = IdentityConstants.ApplicationScheme;
    options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
});

authentication.AddIdentityCookies();
authentication.AddBearerToken(IdentityConstants.BearerScheme, options =>
{
    // Access token is short-lived (15 minutes) for sensitive enterprise operations
    options.BearerTokenExpiration = TimeSpan.FromMinutes(15);
    // Refresh token is longer-lived (7 days) and validated server-side against SecurityStamp
    options.RefreshTokenExpiration = TimeSpan.FromDays(7);
});
authentication.AddScheme<AuthenticationSchemeOptions, BasicAuthenticationHandler>(
    BasicAuthenticationHandler.SchemeName, _ => { });

// P0-Final (FC-02): test-only auth scheme for positive-path authorization tests.
// Registered only in the Testing environment AND only when Testing:EnableTestAuth=true,
// which no real deployment ever sets. The handler itself re-checks both gates.
var testAuthEnabled = builder.Environment.IsEnvironment("Testing") && builder.Configuration.GetValue("Testing:EnableTestAuth", false);
if (testAuthEnabled)
{
    authentication.AddScheme<AuthenticationSchemeOptions, TestAuthenticationHandler>(
        TestAuthenticationHandler.SchemeName, _ => { });
}

var msClientId = builder.Configuration["Authentication:Microsoft:ClientId"];
var msClientSecret = builder.Configuration["Authentication:Microsoft:ClientSecret"];
if (!string.IsNullOrEmpty(msClientId) && !string.IsNullOrEmpty(msClientSecret))
{
    authentication.AddMicrosoftAccount(options =>
    {
        options.ClientId = msClientId;
        options.ClientSecret = msClientSecret;
        options.CorrelationCookie.SameSite = SameSiteMode.Lax;
        options.CorrelationCookie.SecurePolicy = cookieSecurePolicy;
        options.Events.OnRedirectToAuthorizationEndpoint = context =>
        {
            var redirectUri = context.RedirectUri;
            if (context.Properties.Items.ContainsKey("reauth_popup") &&
                !redirectUri.Contains("prompt=", StringComparison.OrdinalIgnoreCase))
            {
                redirectUri += (redirectUri.Contains('?') ? "&" : "?") + "prompt=login";
            }
            context.Response.Redirect(redirectUri);
            return Task.CompletedTask;
        };
        options.Events.OnRemoteFailure = async context =>
        {
            var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("MicrosoftAuth");
            logger.LogError(context.Failure, "Microsoft OAuth callback failed on {Scheme}://{Host}{Path}",
                context.Request.Scheme, context.Request.Host, context.Request.Path);

            if (context.Properties?.Items.ContainsKey("reauth_popup") == true)
            {
                context.Response.ContentType = "text/html; charset=utf-8";
                await context.Response.WriteAsync("""
                    <!DOCTYPE html>
                    <html lang="ar" dir="rtl"><head><meta charset="utf-8"><title>فشل التحقق</title></head>
                    <body><script>
                    if (window.opener) {
                        window.opener.postMessage({ type: 'hr-ms-reauth', success: false, error: 'تعذّر إكمال التحقق عبر Microsoft. يرجى المحاولة مرة أخرى.' }, window.location.origin);
                    }
                    window.close();
                    </script></body></html>
                    """);
                context.HandleResponse();
                return;
            }

            context.Response.Redirect("/Account/Login?error=microsoft_auth_failed");
            context.HandleResponse();
        };
    });
}

var authBuilder = builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AuthorizationPolicies.ApiBearer, policy =>
    {
        policy.AddAuthenticationSchemes(
            IdentityConstants.BearerScheme,
            IdentityConstants.ApplicationScheme);
        if (testAuthEnabled)
        {
            policy.AddAuthenticationSchemes(TestAuthenticationHandler.SchemeName);
        }
        policy.RequireAuthenticatedUser();
    })
    .AddPolicy(AuthorizationPolicies.IntegrationBasic, policy =>
    {
        policy.AddAuthenticationSchemes(BasicAuthenticationHandler.SchemeName);
        policy.RequireAuthenticatedUser();
    })
    .AddPolicy(AuthorizationPolicies.ProfilePhotoRead, policy =>
    {
        policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme, IdentityConstants.ApplicationScheme);
        policy.AddRequirements(new PermissionRequirement(Permissions.ProfilePhotoRead));
    })
    .AddPolicy(AuthorizationPolicies.ProfilePhotoUpload, policy =>
    {
        policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme, IdentityConstants.ApplicationScheme);
        policy.AddRequirements(new PermissionRequirement(Permissions.ProfilePhotoUpload));
    })
    .AddPolicy(AuthorizationPolicies.ProfilePhotoDelete, policy =>
    {
        policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme, IdentityConstants.ApplicationScheme);
        policy.AddRequirements(new PermissionRequirement(Permissions.ProfilePhotoDelete));
    })
    .AddPolicy(AuthorizationPolicies.ProfilePhotoReplace, policy =>
    {
        policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme, IdentityConstants.ApplicationScheme);
        policy.AddRequirements(new PermissionRequirement(Permissions.ProfilePhotoReplace));
    })
    .AddPolicy(AuthorizationPolicies.ManageUsers, policy =>
    {
        policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme, IdentityConstants.ApplicationScheme);
        policy.AddRequirements(new PermissionRequirement(Permissions.ManageUsers));
    })
    .AddPolicy(AuthorizationPolicies.ManageDevices, policy =>
    {
        policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme, IdentityConstants.ApplicationScheme);
        policy.AddRequirements(new PermissionRequirement(Permissions.ManageDevices));
    })
    .AddPolicy(AuthorizationPolicies.ViewAuditLogs, policy =>
    {
        policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme, IdentityConstants.ApplicationScheme);
        policy.AddRequirements(new PermissionRequirement(Permissions.ViewAuditLogs));
    })
    .AddPolicy(AuthorizationPolicies.ManageWorkflows, policy =>
    {
        policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme, IdentityConstants.ApplicationScheme);
        policy.AddRequirements(new PermissionRequirement(Permissions.ManageWorkflows));
    })
    .AddPolicy(AuthorizationPolicies.ImportEmployees, policy =>
    {
        policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme, IdentityConstants.ApplicationScheme);
        policy.AddRequirements(new PermissionRequirement(Permissions.ImportEmployees));
    })
    .AddPolicy(AuthorizationPolicies.ImportAppreciationLetters, policy =>
    {
        policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme, IdentityConstants.ApplicationScheme);
        policy.AddRequirements(new PermissionRequirement(Permissions.ImportAppreciationLetters));
    })
    .AddPolicy(AuthorizationPolicies.ImportJobTitles, policy =>
    {
        policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme, IdentityConstants.ApplicationScheme);
        policy.RequireAssertion(ctx =>
            ctx.User.IsInRole("Admin") ||
            ctx.User.HasClaim(c => (c.Type == "permission" || c.Type == "Permission") &&
                                   (c.Value.Equals(Permissions.ImportJobTitles, StringComparison.OrdinalIgnoreCase) ||
                                    c.Value.Equals(Permissions.ImportEmployees, StringComparison.OrdinalIgnoreCase))));
    })
    .AddPolicy(AuthorizationPolicies.ImportLastAllowanceDate, policy =>
    {
        policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme, IdentityConstants.ApplicationScheme);
        policy.RequireAssertion(ctx =>
            ctx.User.IsInRole("Admin") ||
            ctx.User.HasClaim(c => (c.Type == "permission" || c.Type == "Permission") &&
                                   (c.Value.Equals(Permissions.ImportLastAllowanceDate, StringComparison.OrdinalIgnoreCase) ||
                                    c.Value.Equals(Permissions.ImportEmployees, StringComparison.OrdinalIgnoreCase))));
    })
    .AddPolicy(AuthorizationPolicies.ManageFeedback, policy =>
    {
        policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme, IdentityConstants.ApplicationScheme);
        policy.AddRequirements(new PermissionRequirement(Permissions.ManageFeedback));
    })
    .AddPolicy(AuthorizationPolicies.AdminOnly, policy =>
    {
        policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme, IdentityConstants.ApplicationScheme);
        policy.RequireRole("Admin");
    })
    .AddPolicy(AuthorizationPolicies.Staff, policy =>
    {
        policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme, IdentityConstants.ApplicationScheme);
        policy.RequireRole(StaffRoles.All);
    })
    .AddPolicy(AuthorizationPolicies.ManageCanva, policy =>
    {
        policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme, IdentityConstants.ApplicationScheme);
        policy.RequireRole("Admin", "HRManager");
    })
    .AddPolicy(AuthorizationPolicies.FormationDashboard, policy =>
    {
        policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme, IdentityConstants.ApplicationScheme);
        policy.AddRequirements(new PermissionRequirement(Permissions.FormationDashboardView));
    });

// Register all fine-grained feature permissions (*.View and *.Edit) dynamically as authorization policies
foreach (var permissionCode in FeaturePermissionCatalog.AllPermissionCodes)
{
    authBuilder.AddPolicy(permissionCode, policy =>
    {
        policy.AddAuthenticationSchemes(IdentityConstants.BearerScheme, IdentityConstants.ApplicationScheme);
        policy.AddRequirements(new PermissionRequirement(permissionCode));
    });
}

var connectionString = builder.Configuration.GetConnectionString("liveDB");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("Connection string 'liveDB' is required (automatic fallback to DefaultConnection is prohibited).");
}

// P0-Final (FC-01): centralized, fail-closed database connection policy.
// The trusted policy is loaded independently from mutable app configuration so simultaneous
// modification of ConnectionStrings and allowlist entries cannot authorize an unintended target.
var databaseSecurity = TrustedDatabasePolicyProvider.ResolveAndValidate(
    builder.Configuration,
    builder.Environment.ContentRootPath,
    builder.Environment.EnvironmentName);

builder.Services.AddOptions<DatabaseSecurityOptions>()
    .Configure(opts =>
    {
        opts.EnforceAllowlist = databaseSecurity.EnforceAllowlist;
        opts.AllowExternalServers = databaseSecurity.AllowExternalServers;
        opts.AllowedServer = databaseSecurity.AllowedServer;
        opts.AllowedDatabase = databaseSecurity.AllowedDatabase;
        opts.AllowTestAccessToProduction = databaseSecurity.AllowTestAccessToProduction;
        opts.AllowAutomaticMigrations = databaseSecurity.AllowAutomaticMigrations;
        opts.AllowAutomaticDatabaseCreation = databaseSecurity.AllowAutomaticDatabaseCreation;
        opts.AllowUnvalidatedCertificates = databaseSecurity.AllowUnvalidatedCertificates;
        opts.ConnectionTimeoutSeconds = databaseSecurity.ConnectionTimeoutSeconds;
        opts.AllowSqlAuthentication = databaseSecurity.AllowSqlAuthentication;
    })
    .Validate(options =>
    {
        if (!DatabaseSecurityOptions.Validate(options))
        {
            return false;
        }
        if (builder.Environment.IsProduction() &&
            (options.AllowAutomaticMigrations || options.AllowAutomaticDatabaseCreation || options.AllowUnvalidatedCertificates))
        {
            return false;
        }
        return true;
    }, "DatabaseSecurity policy is invalid or attempts to weaken Production/allowlist guarantees.")
    .ValidateOnStart();

DatabaseConnectionValidator.ValidateOrThrow(connectionString, databaseSecurity, builder.Environment.EnvironmentName);

builder.Services.AddSingleton(_ =>
    new DatabaseConnectionGuardInterceptor(databaseSecurity, builder.Environment.EnvironmentName));
builder.Services.AddDbContext<ApplicationDbContext>((services, options) =>
{
    options.UseSqlServer(connectionString);
    options.AddInterceptors(services.GetRequiredService<DatabaseConnectionGuardInterceptor>());
    options.AddInterceptors(services.GetRequiredService<ActionLoggingInterceptor>());
});
builder.Services.AddDbContextFactory<ApplicationDbContext>((services, options) =>
{
    options.UseSqlServer(connectionString);
    options.AddInterceptors(services.GetRequiredService<DatabaseConnectionGuardInterceptor>());
    options.AddInterceptors(services.GetRequiredService<ActionLoggingInterceptor>());
}, ServiceLifetime.Scoped);

builder.Services.AddQuickGridEntityFrameworkAdapter();
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddIdentityCore<ApplicationUser>(options =>
    {
        options.SignIn.RequireConfirmedAccount = false;
        options.Stores.SchemaVersion = IdentitySchemaVersions.Version3;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        // Length beats composition rules (NIST 800-63B). Existing passwords keep
        // working; the rule applies whenever a password is set or changed.
        options.Password.RequiredLength = 10;
        options.Password.RequiredUniqueChars = 4;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddSignInManager()
    .AddClaimsPrincipalFactory<ApplicationUserClaimsPrincipalFactory>()
    .AddDefaultTokenProviders();

// Permission claims are baked into the login cookie. The validator rebuilds them
// from the database on this interval, so permission changes made on the Users page
// reach the user on their next page load instead of after the default 30 minutes.
builder.Services.Configure<SecurityStampValidatorOptions>(options =>
    options.ValidationInterval = TimeSpan.FromMinutes(1));

// P0-04 (SEC-SESS-03): browser session idle and absolute timeouts (configurable).
var cookieIdleTimeout = TimeSpan.FromMinutes(builder.Configuration.GetValue<int?>("Authentication:Cookie:IdleTimeoutMinutes") ?? 60);
var cookieAbsoluteTimeout = TimeSpan.FromHours(builder.Configuration.GetValue<int?>("Authentication:Cookie:AbsoluteTimeoutHours") ?? 12);

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = cookieSecurePolicy;
    options.ExpireTimeSpan = cookieIdleTimeout;
    options.SlidingExpiration = true;

    // Absolute lifetime: however active, a browser session must re-authenticate after
    // AbsoluteTimeoutHours. Chained in front of Identity's security-stamp validation.
    // IssuedUtc is reset on every sliding renewal, so the original sign-in instant is kept
    // in the ticket's properties (preserved across renewals).
    const string authTimeKey = "hr_auth_time";
    var originalSigningIn = options.Events.OnSigningIn;
    options.Events.OnSigningIn = async context =>
    {
        if (!context.Properties.Items.ContainsKey(authTimeKey))
        {
            context.Properties.Items[authTimeKey] = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        if (originalSigningIn is not null)
        {
            await originalSigningIn(context);
        }
    };

    var stampValidation = options.Events.OnValidatePrincipal;
    options.Events.OnValidatePrincipal = async context =>
    {
        var signedInAt = context.Properties.Items.TryGetValue(authTimeKey, out var raw) &&
                         long.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var unix)
            ? DateTimeOffset.FromUnixTimeSeconds(unix)
            : context.Properties.IssuedUtc;

        if (signedInAt is { } issued &&
            DateTimeOffset.UtcNow - issued > cookieAbsoluteTimeout)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            return;
        }

        if (stampValidation is not null)
        {
            await stampValidation(context);
        }
    };
    options.Events.OnRedirectToLogin = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }

        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };

    options.Events.OnRedirectToAccessDenied = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
});
builder.Services.AddSingleton<IEmailSender<ApplicationUser>, IdentityNoOpEmailSender>();

// OpenAPI / Swagger Documentation
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "API.HR.Node - Enterprise HR & Biometric Passkey API",
        Version = "v1",
        Description = "Comprehensive Enterprise HR API providing Authentication (Passkeys / WebAuthn FIDO2 Biometrics, Microsoft Entra ID, Local Identity), Employee Profile Management (/api/employees/me), Single Mobile Device Binding, Remote Force Logout, Photo Storage, and Security Audit Logging."
    });

    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "Enter JWT Bearer token",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT"
    });

    c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });
});

var app = builder.Build();

// Migrations, roles, the one-time bootstrap administrator, reference data.
await StartupSeeder.RunAsync(app);

// Configure the HTTP request pipeline.
app.UseForwardedHeaders();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "API.HR.Node v1");
        c.DocumentTitle = "API.HR.Node - API Documentation";
    });
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

// Security Headers Middleware
app.Use(async (context, next) =>
{
    context.Response.Headers.Append("X-Content-Type-Options", "nosniff");
    context.Response.Headers.Append("Referrer-Policy", "strict-origin-when-cross-origin");
    context.Response.Headers.Append("Permissions-Policy", "camera=(), microphone=(), geolocation=(self)");
    context.Response.Headers.Append("X-Frame-Options", "SAMEORIGIN");
    // P0-Final (FC-06): browsers deliver Content-Security-Policy violation reports here.
    context.Response.Headers.Append("Reporting-Endpoints", "csp-endpoint=\"/api/csp-report\"");
    // Scripts only from this origin: an injected <script src> or a plugin object
    // cannot load, forms cannot post to other sites, and <base> cannot be moved.
    //
    // Remaining exceptions, each with a concrete reason (see
    // Docs/Maturity/P0-Final/Security_Findings_Register.md, SEC-HTTP-03):
    //  - 'unsafe-inline' (script-src): REQUIRED by the framework-generated
    //    <ImportMap> inline block in App.razor (asset fingerprinting). All hand-written
    //    inline scripts were moved to external files (FC-06); the import map has no
    //    nonce support. style-src keeps 'unsafe-inline' for the design system's style=""
    //    attributes (hundreds of components).
    //  - 'wasm-unsafe-eval': REQUIRED by the tesseract.js OCR engine (passport MRZ
    //    reading) which compiles WASM at runtime.
    //  - img-src https:: map tiles and externally hosted images.
    var systemsService = context.RequestServices.GetService<API.HR.Node.Services.Systems.IConnectedSystemsService>();
    var iframeOrigins = systemsService?.GetAllowedIframeOrigins() ?? Array.Empty<string>();
    var frameSrcDirective = iframeOrigins.Count == 0
        ? "frame-src 'self' blob:"
        : $"frame-src 'self' blob: {string.Join(' ', iframeOrigins)}";

    context.Response.Headers.Append("Content-Security-Policy", string.Join("; ",
        "default-src 'self'",
        "script-src 'self' 'unsafe-inline' 'wasm-unsafe-eval'",
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com",
        "font-src 'self' data: https://fonts.gstatic.com",
        "img-src 'self' data: blob: https:",
        isDevEnvironment
            ? "connect-src 'self' ws: wss: blob: data: http://localhost:* https://localhost:*"
            : "connect-src 'self' wss: blob: data:",
        frameSrcDirective,
        "worker-src 'self' blob:",
        "object-src 'none'",
        "base-uri 'self'",
        "frame-ancestors 'self'",
        "form-action 'self' https://login.microsoftonline.com https://login.live.com",
        "report-uri /api/csp-report",
        "report-to csp-endpoint"));
    await next();
});

app.UseRateLimiter();

app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/api"),
    branch => branch.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true));

app.UseHttpsRedirection();
app.UseCookiePolicy();
app.UseAntiforgery();

var staticFileProvider = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
staticFileProvider.Mappings[".wasm"] = "application/wasm";
staticFileProvider.Mappings[".traineddata"] = "application/octet-stream";
staticFileProvider.Mappings[".gz"] = "application/gzip";

app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = staticFileProvider
});

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// P0-Final (FC-06): Content-Security-Policy violation reporting. Anonymous by design —
// browsers send reports without credentials. Only the directive/URI metadata is logged,
// sanitized and size-capped, never arbitrary page content.
app.MapPost("/api/csp-report", async (HttpContext context, ILoggerFactory loggerFactory) =>
{
    CspViolationReport? report;
    try
    {
        report = await System.Text.Json.JsonSerializer.DeserializeAsync<CspViolationReport>(
            context.Request.Body, cancellationToken: context.RequestAborted);
    }
    catch
    {
        return Results.BadRequest();
    }
    if (report?.CspReport is null)
    {
        return Results.Ok();
    }

    var r = report.CspReport;
    var logger = loggerFactory.CreateLogger("CspReport");
    string Clean(string? value, int max) =>
        API.HR.Node.Services.Logging.LogSanitizer.ForLog(value ?? "-")[..Math.Min(max, API.HR.Node.Services.Logging.LogSanitizer.ForLog(value ?? "-").Length)];
    logger.LogWarning(
        "CSP violation: directive={Directive} blocked={BlockedUri} document={DocumentUri} disposition={Disposition}",
        Clean(r.ViolatedDirective ?? r.EffectiveDirective, 120),
        Clean(r.BlockedUri, 200),
        Clean(r.DocumentUri, 200),
        r.Disposition ?? "-");
    return Results.Ok();
}).AllowAnonymous()
  .DisableAntiforgery()
  .WithName("CspReport")
  .ExcludeFromDescription();

// Add additional endpoints required by the Identity /Account Razor components.
app.MapAdditionalIdentityEndpoints();
// P0-03 (SEC-AUTHZ-14): deny by default. Every API endpoint requires an authenticated
// caller (bearer or cookie) unless it explicitly opts out with AllowAnonymous
// (sign-in, refresh, logout, passkey login, OAuth callback, connectivity probe).
var api = app.MapGroup(string.Empty)
    .RequireAuthorization(AuthorizationPolicies.ApiBearer);

api.MapAuthEndpoints();
api.MapPasskeyEndpoints();
api.MapEmployeeEndpoints();
api.MapEmployeeProfilePhotoEndpoints();
api.MapEmployeeImportEndpoints();
api.MapExcelImportEndpoints();
api.MapEmployeeStatisticsEndpoints();
api.MapAppreciationLetterImportEndpoints();
api.MapLeaveEndpoints();
api.MapWorkflowEndpoints();
api.MapWorkContinuationEndpoints();
api.MapNotificationEndpoints();
api.MapEmployeeDossierPdfEndpoints();
api.MapCareerMovementEndpoints();
api.MapCourseEndpoints();
api.MapEmployeeCivilDataEndpoints();
api.MapSalaryScaleEndpoints();
api.MapCanvaEndpoints();
api.MapEmployeeFeedbackEndpoints();
api.MapEmployeeResidenceEndpoints();
api.MapNationalCardEndpoints();
api.MapEmployeePassportEndpoints();
api.MapEmployeeDocumentsEndpoints();
api.MapUserActivityEndpoints();
api.MapHonorBoardEndpoints();
api.MapConnectedSystemsEndpoints();

// Pre-login probe (decides whether domain sign-in is offered): deliberately anonymous.
api.MapGet("/api/network/aml-connectivity", (API.HR.Node.Services.Network.IAmlConnectivityService net) =>
    Results.Ok(new { isConnected = net.IsAmlConnected }))
    .AllowAnonymous();

app.Run();

// P0-Final (FC-06): CSP violation report payload (browser Reporting API format).
internal sealed class CspViolationReport
{
    [System.Text.Json.Serialization.JsonPropertyName("csp-report")]
    public CspReportBody? CspReport { get; set; }
}

internal sealed class CspReportBody
{
    [System.Text.Json.Serialization.JsonPropertyName("document-uri")] public string? DocumentUri { get; set; }
    [System.Text.Json.Serialization.JsonPropertyName("violated-directive")] public string? ViolatedDirective { get; set; }
    [System.Text.Json.Serialization.JsonPropertyName("effective-directive")] public string? EffectiveDirective { get; set; }
    [System.Text.Json.Serialization.JsonPropertyName("blocked-uri")] public string? BlockedUri { get; set; }
    [System.Text.Json.Serialization.JsonPropertyName("disposition")] public string? Disposition { get; set; }
}
