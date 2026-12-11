# P0 Remediation Register

One line per finding; details in P0_Security_Findings.md.

| ID | Category | Finding | Severity | Status | Verification | Residual risk |
|---|---|---|---|---|---|---|
| LIC-01 | P0-01 | SixLabors.ImageSharp licence check bypassed | Critical (compliance) | Verified | All existing UploadValidationTests run against SkiaImageProcessor; licence gate negative test (denied package fails, exit 1). | None for this package. |
| LIC-02 | P0-01 | FluentAssertions 8.x is commercially licensed | High (compliance) | Verified | Full test suite compiles and runs on 7.2.2; licence gate negative test. | None. |
| LIC-03 | P0-01 | QuestPDF Community licence hard-coded | High (compliance) | Requires Institutional Approval | Startup verified: without the setting in Production the host fails with an explicit message (observed with dotnet ef under ASPNETCORE_ENVIRONMENT=Production); tests set it explicitly. | Institution must confirm eligibility or buy Professional/Enterprise, then set Licensing:QuestPdf per environment. |
| LIC-04 | P0-01 | ApexCharts 8.2.0 (client) has a revenue-based commercial licence | Medium (compliance) | Requires Institutional Approval | Licence gate output lists it as 'Requires Institutional Approval'. | Commercial licence or replacement decision needed. |
| LIC-05 | P0-01 | No SBOM, no licence inventory, no licence gate | High (governance) | Verified | Gate run on the real SBOM (exit 0, 2 pending decisions) and on a crafted bad SBOM (exit 1, 3 violations). | Gate first runs on GitHub after merge. |
| SEC-CFG-01 | P0-02 | User secrets overrode environment variables outside Development | High | Verified | Integration test host now resolves the LocalDB override (guard reports LocalDB target); 9 integration tests pass. | Developers' user secrets still hold a remote connection string; see IR-01 and R-01. |
| SEC-CFG-02 | P0-02 | Secret scan of repository | Info | Verified | Manual targeted scan; regex scan of all changed files (only synthetic test values matched). | History scan is report-only by design. |
| SEC-CFG-03 | P0-02 | TrustServerCertificate=True in connection strings | Medium | Requires Institutional Approval | - | Deploy the SQL Server certificate chain, then set Encrypt=Strict / TrustServerCertificate=False. |
| SEC-CFG-04 | P0-02 | Strongly-typed options validated on start | Low | Verified | Unit test SEC_AUTHN_ApiSessionOptions_RejectsNonPositiveLifetimes. | Older option classes are not all validated on start (P1). |
| SEC-CFG-05 | P0-02 | Data Protection keys unencrypted on non-Windows hosts | Medium | Not Started | Code review. | Add certificate-based key protection if a Linux host is introduced. |
| SEC-AUTHZ-01 | P0-03 | Every employee counted as staff (IsStaff) | Critical | Verified | Unit tests SEC_AUTHZ_01_* (5 tests). | None known for these call sites. |
| SEC-AUTHZ-02 | P0-03 | IDOR: write another employee's passport / residence / national-card images | Critical | Verified | RecordAccess unit tests + deny-by-default integration test. | No per-endpoint HTTP test with authenticated users yet (P1). |
| SEC-AUTHZ-03 | P0-03 | Residence card read / enumeration for any employee | High | Verified | Code review + RecordAccess tests. | - |
| SEC-AUTHZ-04 | P0-03 | National card registration for another employee | High | Verified | Code review; deny-by-default integration test. | - |
| SEC-AUTHZ-05 | P0-03 | Id / EmployeeID collision in national-card lookup | Medium | Verified | Code review; NationalCardTests. | - |
| SEC-AUTHZ-06 | P0-03 | UI IDOR: any employee could open any employee file | Critical | Fixed | Code review; build. | No bUnit component test (P1). |
| SEC-AUTHZ-07 | P0-03 | Full dossier PDF export of any employee | High | Verified | RecordAccess unit tests. | - |
| SEC-AUTHZ-08 | P0-03 | BFLA: any user could create pre-approved training records | High | Verified | Integration test SEC_AUTHZ_03_PrivilegedFunctions_RequireTheirFeaturePermission. | - |
| SEC-AUTHZ-09 | P0-03 | Read-only photo roles could modify/delete other employees' photos | Medium | Verified | Existing photo tests; code review. | - |
| SEC-AUTHZ-10 | P0-03 | Any user could start any workflow for any entity | High | Verified | Code review; workflow tests. | - |
| SEC-AUTHZ-11 | P0-03 | Workflow definitions editable by operators | High | Verified | Code review. | - |
| SEC-AUTHZ-12 | P0-03 | Task reassignment without visibility / state checks | High | Verified | Code review; workflow tests. | - |
| SEC-AUTHZ-13 | P0-03 | Claims transformation failed open | High | Verified | Existing ForceLogout tests; integration tests. | No dedicated unit test of each SyncOutcome (P1). |
| SEC-AUTHZ-14 | P0-03 | No deny-by-default for API endpoints | High | Verified | Integration test enumerates EVERY /api/ endpoint and fails on any unexpected anonymous one; unauthenticated GETs rejected. | Blazor pages rely on their own [Authorize] attributes (not covered by this test). |
| SEC-AUTHZ-15 | P0-03 | Formation (org-unit) scope not enforced uniformly | Medium | Requires Institutional Approval | - | Define the org-unit access rule, then add it to RecordAccess. |
| SEC-AUTHN-01 | P0-04 | Refresh tokens: no rotation, replay detection or revocation | Critical | Verified | Unit tests: rotation, replay, hashed storage, malformed/unknown, legacy single use (2), expiry; integration: refresh with unknown token = 401. | Concurrency proven on InMemory ConcurrencyCheck; SQL Server row-level behaviour covered by the same token (rowversion-free) check. |
| SEC-AUTHN-02 | P0-04 | Sessions survived password change, lockout and device unbinding | High | Verified | Unit tests SEC_AUTHN_02_* (stamp, lockout, device unbound). | - |
| SEC-AUTHN-03 | P0-04 | No API logout / global logout | High | Verified | Unit test SEC_AUTHN_03_Logout...; integration test logout = 204. | Mobile app must call logout to benefit (optional, backwards compatible). |
| SEC-AUTHN-04 | P0-04 | AD login bound accounts by e-mail prefix | Critical | Fixed | Code review; build; existing auth tests. | No AD integration test (needs a directory). |
| SEC-AUTHN-05 | P0-04 | Microsoft identity linked to another account continued sign-in | High | Fixed | Code review. | - |
| SEC-AUTHN-06 | P0-04 | User enumeration on password login | Medium | Fixed | Code review; auth tests. | - |
| SEC-AUTHN-07 | P0-04 | Browser session timeouts | Medium | Fixed | Code review; integration host start. | No automated time-travel test of the cookie (P1). |
| SEC-PRIV-01 | P0-05 | Activity tracker recorded values typed into every field | High | Verified | JS parses (node); unit tests SEC_PRIV_01_RedactIdentifiers (5 cases). | Already-recorded historical values remain in existing activity files until retention removes them (no production data deleted). |
| SEC-PRIV-02 | P0-05 | Personal data and tokens written to logs | Medium | Verified | Unit test SEC_PRIV_02_Masking_HidesPersonalDataInLogs. | Search was pattern-based; structured-logging review continues in P1. |
| SEC-PRIV-03 | P0-05 | Telegram bot self-authorisation with default PIN 1234 | High | Fixed | Code review; build. | Whether staff data may be sent to Telegram at all is an institutional decision (R-06). |
| SEC-PRIV-04 | P0-05 | Unbounded retention of activity trails and token rows | Medium | Fixed | Code review. | Retention periods need institutional confirmation (R-07). |
| SEC-PRIV-05 | P0-05 | Identity data stored without application-level encryption | Medium | Requires Institutional Approval | - | Decide on TDE / Always Encrypted / storage encryption; then a reversible, staged data migration. |
| SEC-DB-01 | P0-06 | Financial account RowVersion missing from migrations (schema drift) | Critical | Verified | LocalDB: fresh apply; drifted schema apply; rollback to 20261021080951 and re-apply; has-pending-model-changes = none. | - |
| SEC-DB-02 | P0-06 | PendingModelChangesWarning suppressed | High | Verified | Local: 'No changes have been made to the model since the last migration.' | - |
| SEC-DB-03 | P0-06 | Race conditions without database constraints | High | Verified | LocalDB: pre-flight blocked a synthetic duplicate (THROW 50002, full rollback, rows unchanged); migration applied after cleanup of synthetic rows. | Production must be checked for duplicates before deployment (the migration stops safely if any exist). |
| SEC-DB-04 | P0-06 | Development-only raw DDL duplicates migrations | Low | Not Started | Code review. | Remove the Ensure* fallbacks in P1. |
| SEC-HTTP-01 | P0-07 | X-Forwarded-* trusted from any source | High | Fixed | Code review; integration host. | Deployment must list the real proxy addresses. |
| SEC-HTTP-02 | P0-07 | Cookie flags | Medium | Fixed | Code review. | - |
| SEC-HTTP-03 | P0-07 | CSP allowed 'unsafe-eval' | Medium | Verified | Integration test SEC_HTTP_01_SecurityHeaders_ArePresent_AndCspHasNoUnsafeEval. | 'unsafe-inline' remains (R-04). |
| SEC-HTTP-04 | P0-07 | Implicit request size limits | Low | Fixed | Code review. | - |
| SEC-HTTP-05 | P0-07 | Exception messages returned to clients | Medium | Verified | Unit tests SEC_HTTP_05_* (3). | - |
| SEC-HTTP-06 | P0-07 | Antiforgery disabled on some endpoints | Low | Not Applicable | Code review. | R-05. |
| SEC-FILE-01 | P0-08 | Identity-document images saved without validation or scanning | High | Verified | Unit tests SEC_FILE_01/02/04 (valid image, non-image, invalid base64, oversize, fail-closed scan x3, JPEG 2000 only for chip photo, EXIF marker stripped); NationalCardTests with synthetic images. | JPEG 2000 chip photos are not re-encoded (R-09). |
| SEC-FILE-02 | P0-08 | Path traversal via passport number in storage key | High | Verified | Unit test SEC_FILE_03_StorageKey_PathTraversal_IsRefused (4 cases). | - |
| SEC-FILE-03 | P0-08 | Excel import: no ZIP-bomb / signature / size protection | Medium | Verified | Unit tests SEC_FILE_05_* (valid workbook, non-ZIP, ZIP bomb, empty). | No per-import row cap (P1). |
| SEC-FILE-04 | P0-08 | Profile photo pipeline (existing) | Info | Verified | UploadValidationTests (all). | - |
| SEC-LOG-01 | P0-09 | Log injection; no correlation id | Medium | Verified | Unit tests SEC_LOG_01_* (2). | - |
| SEC-LOG-02 | P0-09 | Log and audit entries silently lost | Medium | Fixed | Code review; full suite. | No tamper-evidence (hash chain) for log files (R-08). |
| SEC-LOG-03 | P0-09 | Browser could forge Auth/Security audit events | Medium | Fixed | Code review. | - |
| SEC-DEP-01 | P0-10 | No lock files / no SCA gate / no SDK pin | Medium | Verified | Locked restore OK; 'dotnet list package --vulnerable --include-transitive' = no vulnerable packages; gate script exit 0. | GitHub Actions referenced by tag, not SHA (R-10). |
| SEC-DEP-02 | P0-10 | EF tooling version mismatch | Low | Verified | Migrations generated/applied with 11.0.1. | - |
| SEC-DEP-03 | P0-10 | Redundant / pinned framework packages | Low | Verified | Release build 0 errors; vulnerability scan clean. | - |
| SEC-DEP-04 | P0-10 | xunit 2.9.3 deprecated (legacy) | Low | Not Started | Deprecation report. | P1. |
| SEC-BIZ-01 | P0-11 | Self-approved leave / mass assignment of leave status | High | Fixed | Code review; existing leave tests. | No HTTP test with an authenticated employee (P1). |
| SEC-BIZ-02 | P0-11 | Duplicate / overlapping leave submissions | Medium | Fixed | Code review. | Race window remains without a DB constraint (overlap cannot be a unique index). |
| SEC-BIZ-03 | P0-11 | Financial movement recorded twice on double submit | High | Verified | Unit tests SEC_BIZ_02_* (same key once + balance not doubled; no key keeps behaviour; negative amount rejected). | - |
| SEC-BIZ-04 | P0-11 | Non-atomic workflow start | High | Verified | WorkflowEngine tests (existing) pass. | Notifications are sent from a separate scope inside the transaction window (R-11). |
| SEC-BIZ-05 | P0-11 | Concurrent approvals returned 500 / definitions published from any state | Medium | Fixed | Code review; workflow tests. | - |
| SEC-CICD-01 | P0-12 | Pipeline had no blocking security gates | High | Fixed | Each command executed locally (restore --locked-mode, Release build, filtered tests + coverage 23.79 %, gates, ef commands, CycloneDX). The workflow itself has not yet run on GitHub. | First GitHub run must be observed; adjust runner prerequisites if needed (R-12). |
| SEC-TEST-01 | P0-12 | Integration test host could reach a real database | High | Verified | Guard unit tests (remote, SQLEXPRESS, other LocalDB catalog refused; test DB allowed); integration run blocked all connections before the precedence fix, then passed after it. | - |
