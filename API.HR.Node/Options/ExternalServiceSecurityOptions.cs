namespace API.HR.Node.Options;

/// <summary>
/// P0-Final (FC-05): centralized policy for every connection the system makes outside
/// the institution's own infrastructure. Bound from the "ExternalServices" section.
///
/// Principle: an external integration ships DISABLED until the institution explicitly
/// approves it. Optional services (Telegram) never share employee data by default;
/// mandatory integrations (Microsoft sign-in, on-prem AD) are governed by the approved
/// allowlist, never disabled.
/// </summary>
public sealed class ExternalServiceSecurityOptions
{
    public const string SectionName = "ExternalServices";

    /// <summary>
    /// Master switch for the optional Telegram birthday bot. FALSE by default: even when
    /// the bot's own stored config says IsEnabled, the service stays inert until the
    /// institution sets this switch (an explicit, reviewable approval).
    /// </summary>
    public bool TelegramEnabled { get; set; }

    /// <summary>Default timeout for outbound HTTP calls to approved services.</summary>
    public int RequestTimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// Domains the application is allowed to call. A request to any other host is a
    /// policy violation (the SSRF guards in code remain the second line of defence).
    /// </summary>
    public string[] ApprovedDomains { get; set; } =
    [
        "api.telegram.org",
        "graph.microsoft.com",
        "login.microsoftonline.com",
        "login.live.com",
        "www.canva.com",
        "api.canva.com",
        "fonts.googleapis.com",
        "fonts.gstatic.com"
    ];

    public bool IsDomainApproved(Uri uri) =>
        ApprovedDomains.Any(d => string.Equals(uri.Host, d, StringComparison.OrdinalIgnoreCase));
}
