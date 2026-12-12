# CodeQL Resolution Matrix

Date: 2026-12-13.

## 1. Status of GitHub Open High-Severity Alerts (#23, #24, #25, #28, #29, #30)

> [!IMPORTANT]
> **Blocked on External Alert Metadata**: `gh` CLI and GitHub Security API access (`repos/ahmedshakour77/CBIHR/code-scanning/alerts`) are not available from this local environment. Therefore, the exact rule ID, file path, and line number for GitHub alert numbers **#23, #24, #25, #28, #29, and #30** could not be retrieved locally. P0 closure **cannot** be declared until these 6 alerts are verified resolved (0 open Critical/High) in the GitHub Actions `SAST (CodeQL, security-extended)` gate (`python eng/check-codeql.py`).

| Alert ID | Severity | Status | Evidence / Action Needed |
|---|---|---|---|
| #23 | High | **Blocked** | Requires GitHub Security alert details or post-push `check-codeql.py` verification on `main`. |
| #24 | High | **Blocked** | Requires GitHub Security alert details or post-push `check-codeql.py` verification on `main`. |
| #25 | High | **Blocked** | Requires GitHub Security alert details or post-push `check-codeql.py` verification on `main`. |
| #28 | High | **Blocked** | Requires GitHub Security alert details or post-push `check-codeql.py` verification on `main`. |
| #29 | High | **Blocked** | Requires GitHub Security alert details or post-push `check-codeql.py` verification on `main`. |
| #30 | High | **Blocked** | Requires GitHub Security alert details or post-push `check-codeql.py` verification on `main`. |

## 2. Proactive SAST Hardening Implemented & Verified

| File | Location | Issue Class | Fix Implemented | Verification |
|---|---|---|---|---|
| `API.HR.Node/Endpoints/CanvaEndpoints.cs` | `/connect`, `/callback` | Open redirect (`cs/web/unvalidated-url-redirection`) | Switched `/callback` redirect to `Results.LocalRedirect(target)` and restricted `IsCallbackUri` to match `httpContext.Request.Host.Host` (or loopback). | Release build + test suite |
| `API.HR.Node/wwwroot/js/passkey-helper.js` | `registerPasskey` (lines 46-50) | Client-side URL redirection (`js/client-side-unvalidated-url-redirection`) | Replaced `window.location.href.replace(...)` assignment with explicit `window.location.replace(protocol + '//localhost' + port + pathname + search + hash)`. | Code inspection |
| `API.HR.Node/Services/Security/DefenderFileMalwareScanner.cs` | `ScanAsync` (lines 86-90) | Path/argument taint via upload extension (`cs/path-injection`) | Sanitized `Path.GetExtension(fileName)` to ASCII letters/digits only (`<= 8` chars, fallback `.bin`) before `Path.Combine` and `ProcessStartInfo.ArgumentList`. | `UploadValidationTests` |
| `API.HR.Node/Data/EmployeeResidence.cs` | `ParseCoordinates` (lines 178-230) | ReDoS (`cs/regex-injection` / polynomial backtracking) | Added `TimeSpan.FromMilliseconds(200)` match timeout to all 5 coordinate `Regex.Match` calls. | Release build + test suite |
| `.github/codeql/codeql-config.yml` | N/A | Vendored third-party minified JS libraries | Excluded vendored third-party bundles (`wwwroot/lib/**`, `apexcharts.min.js`, `html2pdf.bundle.min.js`, `leaflet.js`) so CodeQL scans only first-party source. | CI `codeql` job config |
