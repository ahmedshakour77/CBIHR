using System.Net;
using System.Text;
using FluentAssertions;
using Xunit;

namespace API.HR.Node.Tests;

/// <summary>
/// P0-Final (FC-06): the hardened Content-Security-Policy is delivered on every
/// response, and the anonymous violation-report endpoint accepts browser reports.
/// </summary>
[Trait("Category", "Integration")]
[Collection("IsolatedAppCollection")]
public sealed class CspReportingIntegrationTests(IsolatedAppFactory factory)
{
    [Fact]
    public async Task Security_headers_include_hardened_csp_with_reporting()
    {
        using var client = factory.CreateClient();
        // The security-headers middleware runs on EVERY response. ("/" redirects to the
        // login page, which returns 500 in the Testing host for a pre-existing,
        // P0-unrelated prerendering reason — verified identical at pre-P0-Final HEAD.)
        var response = await client.GetAsync("/Account/Login");

        response.Headers.Should().ContainKey("Reporting-Endpoints");

        var csp = string.Join(" ", response.Headers.GetValues("Content-Security-Policy"));
        csp.Should().Contain("default-src 'self'");
        csp.Should().Contain("script-src 'self' 'unsafe-inline' 'wasm-unsafe-eval'");
        csp.Should().NotContain("'unsafe-eval'", "plain unsafe-eval stays removed (tesseract needs only the WASM variant)");
        csp.Should().Contain("object-src 'none'");
        csp.Should().Contain("frame-ancestors 'self'");
        csp.Should().Contain("form-action 'self'");
        csp.Should().Contain("report-uri /api/csp-report");
        csp.Should().Contain("report-to csp-endpoint");
    }

    [Fact]
    public async Task Csp_report_endpoint_accepts_anonymous_browser_reports()
    {
        using var client = factory.CreateClient(); // no credentials, like a browser report
        using var content = new StringContent(
            """{"csp-report":{"document-uri":"https://example.test/","violated-directive":"script-src","blocked-uri":"https://evil.test/x.js","disposition":"enforce"}}""",
            Encoding.UTF8, "application/json");

        var response = await client.PostAsync("/api/csp-report", content);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
