using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace API.HR.Node.Security;

/// <summary>
/// P0-Final (FC-02): test-only authentication scheme used to run POSITIVE-PATH
/// authorization tests with real authenticated identities through the full pipeline
/// (including the database claims synchronization).
///
/// HARD SAFETY GATES — the scheme authenticates only when BOTH hold:
/// 1. the hosting environment is exactly "Testing";
/// 2. configuration Testing:EnableTestAuth is explicitly true (never set in any real
///    deployment — enforced allowlist of the database is what makes Testing safe).
/// In every other situation the handler is inert (no result), so it can never become a
/// backdoor in Development or Production, even if it were accidentally registered.
///
/// The client sends the seeded test username in the X-Test-Auth-User header; the
/// database claims synchronizer then loads the real user (roles, permissions, employee
/// link) from the approved test database, so the identity under test is the genuine
/// stored one, not a fabricated principal.
/// </summary>
public sealed class TestAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "TestBearer";
    public const string UserNameHeader = "X-Test-Auth-User";

    private readonly IHostEnvironment _environment;
    private readonly bool _enabled;

    public TestAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IHostEnvironment environment,
        IConfiguration configuration)
        : base(options, logger, encoder)
    {
        _environment = environment;
        _enabled = configuration.GetValue("Testing:EnableTestAuth", false);
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!IsActive())
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var userName = Request.Headers[UserNameHeader].ToString();
        if (string.IsNullOrWhiteSpace(userName))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, userName), new Claim("sub", userName)],
            SchemeName);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, SchemeName);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }

    private bool IsActive() =>
        _enabled && string.Equals(_environment.EnvironmentName, "Testing", StringComparison.Ordinal);
}
