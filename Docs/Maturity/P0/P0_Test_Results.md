# P0 Test Results

All results below were produced on 2026-12-11 on the development machine (Windows Server 2025, .NET SDK 11.0.100) with synthetic data only. No production database was used by any passing test. The integration tests are physically restricted to an isolated LocalDB database by `LocalDbOnlyConnectionGuard`. See incident IR-01 in `P0_Residual_Risks.md` for the one attempt that occurred before that guard existed.

## 1. Build

| Check | Baseline | After P0 |
|---|---|---|
| `dotnet build API.HR.Node.slnx -c Release` | 0 errors, 217 warnings | **0 errors, 213 warnings** (mostly Blazor analyzers BL0012/BL0013/BL0016 and pre-existing nullable and Fido2-obsolete warnings; none introduced by P0) |
| `dotnet restore --locked-mode` | n/a (no lock files) | Pass |

## 2. Automated tests

| Suite | Baseline | After P0 |
|---|---|---|
| Full suite (Release) | 307 passed / 0 failed | **367 passed / 0 failed / 0 skipped** |
| Unit + security regression (CI Linux filter `Category!=Integration`, Defender excluded) | - | 356 passed |
| Integration (`Category=Integration`, isolated LocalDB) | none | 9 passed |
| Connection-guard tests | none | 4 passed |
| Existing tests changed | - | `UploadValidationTests` now generate synthetic images with SkiaSharp (assertions unchanged); `NationalCardTests` use the real intake pipeline with synthetic images instead of fake bytes; `PasskeyIntegrationHardeningTests` got a using alias. **No test was disabled, skipped or weakened.** One processor message was restored to keep the existing assertion contract. |

New tests (60): 47 in `P0SecurityRegressionTests`, 9 in `EndpointAuthorizationMatrixTests`, 4 in `LocalDbOnlyConnectionGuardTests`.

| Definition-of-Done test area | Tests | Result |
|---|---|---|
| Authorization (IDOR / BFLA / deny-by-default) | `SEC_AUTHZ_01_*` (5), `SEC_AUTHZ_02_*` (5 incl. every-endpoint sweep), `SEC_AUTHZ_03_*` (1) | Pass |
| Refresh token rotation / replay / revocation / concurrency | `SEC_AUTHN_01_*` (6), `SEC_AUTHN_02_*` (3), `SEC_AUTHN_03_*` (3), options validation (1), refresh/logout over HTTP (2) | Pass |
| File protection | `SEC_FILE_01..05_*` (17 incl. theory cases) | Pass |
| Transaction / business integrity | `SEC_BIZ_02_*` (3) + existing `WorkflowEngineTests` (4) | Pass |
| Logging / privacy | `SEC_LOG_01_*` (2), `SEC_PRIV_01_*` (5 cases), `SEC_PRIV_02_*` (1) | Pass |
| Safe errors / headers | `SEC_HTTP_05_*` (3), `SEC_HTTP_01_*` (1) | Pass |

## 3. Coverage

`coverlet.collector` 10.1.1 (MIT), runsettings `API.HR.Node.Tests/coverage.runsettings` (application assembly only; generated code, migrations and `.razor` markup excluded).

| Metric | Value |
|---|---|
| Line coverage (unit + security suite) | **23.79 %** (6 491 / 27 286 lines) |
| CI floor | 23 % (ratchet: raise as coverage grows) |

No baseline coverage exists (no collector was configured before P0).

## 4. Migration validation (LocalDB only, explicit `--connection`)

| Scenario | Result |
|---|---|
| Fresh database: all migrations | Pass |
| Rollback to `20261021080951_AddDriverToEmployeeVehicles` (P0 migrations `Down`) and re-apply | Pass |
| Drifted database (RowVersion and IdempotencyKey added manually, as found in an existing environment) then P0 migrations | Pass (idempotent DDL) |
| Pre-flight duplicate guard (synthetic duplicate active devices) | Migration stopped with THROW 50002, full rollback, rows unchanged; applied after removing the synthetic rows |
| `dotnet ef migrations has-pending-model-changes` | "No changes have been made to the model since the last migration." |

Temporary LocalDB databases were dropped after validation.

## 5. Supply chain

| Check | Result |
|---|---|
| `dotnet list package --vulnerable --include-transitive` | No vulnerable packages (both projects) |
| `eng/check-vulnerabilities.py` | Exit 0 (0 blocking) |
| `dotnet list package --deprecated` | xunit 2.9.3 (legacy) - report only (SEC-DEP-04) |
| CycloneDX SBOM | Generated: CycloneDX 1.7, 77 components (`SBOM.json`) |
| Licence gate on the real SBOM | Exit 0; 2 pending institutional decisions (QuestPDF, ApexCharts) |
| Licence gate negative test | Exit 1 with 3 violations (ImageSharp, FluentAssertions 8, GPL) |

## 6. Not yet executed

The GitHub Actions workflow (`.github/workflows/ci.yml`) has been written and every command in it was run locally, but **the workflow itself has not run on GitHub yet**. In particular gitleaks, CodeQL, artefact attestation and the Windows runner's LocalDB have not been exercised there. The first run must be observed (R-12).

## 7. First GitHub run - secret scanning

The first run of the `secret-scan` job failed the blocking working-tree scan with 4 gitleaks findings (`generic-api-key` class). Review of the candidate lines, with values masked, showed only non-secrets:
- the public FIDO2 Android signing-certificate fingerprint;
- fingerprinted asset names in a Blazor import map (`scratch_home.html`);
- content hashes in `skills-lock.json`;
- synthetic storage paths in photo tests.

`.gitleaks.toml` keeps all default rules and adds four narrow, documented allowlists, one per value class. Locally, each flagged line matches exactly one allowlist and a realistic fake secret matches none. Confirmation is pending the next CI run. If the scan still fails, the redacted SARIF in the `secret-scan` artefact lists the exact file, line and rule.
