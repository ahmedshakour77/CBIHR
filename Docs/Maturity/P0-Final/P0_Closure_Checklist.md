# P0 Closure Checklist

Date: 2026-12-13.

> [!CAUTION]
> **P0 Status: NOT CLOSED** — CodeQL High-severity alerts (#23, #24, #25, #28, #29, #30) and Production infrastructure prerequisites remain open/unverified on GitHub Actions.

| # | Gate / Requirement | Status | Evidence / Blocker |
|---|---|---|---|
| 1 | Zero unresolved Critical CodeQL findings | **Pending CI** | Must be verified on `main` via `eng/check-codeql.py`. |
| 2 | Zero unresolved High CodeQL findings (#23, #24, #25, #28, #29, #30) | **Blocked** | Local environment lacks `gh` CLI / GitHub Security API access to inspect alerts #23–#30. |
| 3 | Mandatory database allowlisting & trusted policy separation | **Verified** | `TrustedDatabasePolicyProvider`, `DatabaseSecurityOptions.Validate`, `DatabaseConnectionValidator.Validate` + `CreateValidatedConnection`, `Program.cs`, `appsettings.json`, `DatabaseConnectionPolicyTests` (470/470 pass). |
| 4 | No automatic fallback to alternative databases | **Verified** | Removed `DefaultConnection` fallback in `Program.cs`; `liveDB` is strictly required. |
| 5 | Release build succeeds | **Verified** | `dotnet build API.HR.Node.slnx --configuration Release` -> 0 Errors. |
| 6 | Unit & Security Regression tests pass | **Verified** | `dotnet test` -> 470 / 470 total (443 / 443 CI unit filter, 0 failed, 0 skipped). |
| 7 | Integration & LocalDB isolation tests pass | **Verified** | CI integration filter -> 31 / 31 passed (0 failed, 0 skipped). |
| 8 | NuGet vulnerable package gate | **Verified** | `eng/check-vulnerabilities.py` -> `Blocking vulnerabilities: 0`. |
| 9 | EF Core migration & rollback gate | **Verified** | Isolated LocalDB CI env added to all 3 EF steps in `.github/workflows/ci.yml`; `has-pending-model-changes` and `migrations script --idempotent` passed locally. |
| 10 | Gitleaks, SBOM, Code Coverage, Provenance | **Pending CI** | Runs in GitHub Actions (`secret-scan`, `sbom-and-licences`, `build-and-test`, `package`). |
| 11 | Production TLS certificate, Windows Firewall, SQL least privilege, TDE | **Pending Deployment Prerequisite** | Requires production infrastructure access (`Production_Deployment_Checklist.md`). |
