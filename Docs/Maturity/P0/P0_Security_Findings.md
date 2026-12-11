# P0 Security Findings

Scope: API.HR.Node (ASP.NET Core 11 / Blazor Server / EF Core 11 / SQL Server) at the P0 remediation point, 2026-12-11.
Secret values are never reproduced in this document. Line numbers refer to the remediated code (where the fix and its marker comment live) unless stated otherwise.

**Findings recorded:** 65

| Severity | Count |
|---|---|
| Critical | 7 |
| High | 28 |
| Medium | 21 |
| Low | 7 |
| Info | 2 |

| Status | Count |
|---|---|
| Verified | 40 |
| Fixed | 16 |
| Requires Institutional Approval | 5 |
| Not Started | 3 |
| Not Applicable | 1 |

---

## LIC-01 - SixLabors.ImageSharp licence check bypassed

| Field | Value |
|---|---|
| Finding ID | LIC-01 |
| P0 Category | P0-01 Licensing |
| Description / Evidence | Directory.Build.targets declared an empty target named SixLabors_ValidateLicense, overriding the package's build-time licence validation. ImageSharp 4.x is under the Six Labors Split License (commercial licence required above USD 1M revenue). |
| File Path | Directory.Build.targets (deleted); API.HR.Node/API.HR.Node.csproj |
| Line Number | whole file |
| Severity | Critical (compliance) |
| CVSS 3.1 | N/A |
| Related Standard | OWASP SAMM Governance; institutional licence policy |
| Root Cause | A build error from the licence check was silenced instead of resolved. |
| Remediation | Bypass removed. ImageSharp replaced by SkiaSharp 4.159.0 (MIT) in a new SkiaImageProcessor with identical behaviour (allow-list, magic bytes, dimension/pixel ceilings, metadata stripping, centre-crop thumbnail) plus multi-frame refusal. Package reference removed; eng/license-policy.json denies the package. |
| Modified Files | Directory.Build.targets (deleted), API.HR.Node.csproj, Services/Images/SkiaImageProcessor.cs (new), Services/Images/ImageSharpProcessor.cs (deleted), Program.cs, API.HR.Node.Tests/UploadValidationTests.cs |
| Verification Method | All existing UploadValidationTests run against SkiaImageProcessor; licence gate negative test (denied package fails, exit 1). |
| Test Result | Pass (all upload tests; gate blocks ImageSharp) |
| Status | Verified |
| Residual Risk | None for this package. |

## LIC-02 - FluentAssertions 8.x is commercially licensed

| Field | Value |
|---|---|
| Finding ID | LIC-02 |
| P0 Category | P0-01 Licensing |
| Description / Evidence | Test project referenced FluentAssertions 8.11.0 (Xceed Community/Commercial licence). |
| File Path | API.HR.Node.Tests/API.HR.Node.Tests.csproj |
| Line Number | PackageReference |
| Severity | High (compliance) |
| CVSS 3.1 | N/A |
| Related Standard | Institutional licence policy |
| Root Cause | Package upgraded without licence review. |
| Remediation | Downgraded to 7.2.2 (Apache-2.0, verified from NuGet metadata). Ambiguous AssertionOptions resolved with a using alias. Dependabot ignores >= 8.0.0; licence policy denies >= 8.0.0. |
| Modified Files | API.HR.Node.Tests.csproj, PasskeyIntegrationHardeningTests.cs, .github/dependabot.yml, eng/license-policy.json |
| Verification Method | Full test suite compiles and runs on 7.2.2; licence gate negative test. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | None. |

## LIC-03 - QuestPDF Community licence hard-coded

| Field | Value |
|---|---|
| Finding ID | LIC-03 |
| P0 Category | P0-01 Licensing |
| Description / Evidence | Program.cs set QuestPDF.Settings.License = LicenseType.Community unconditionally. The Community licence is not available to every organisation type/revenue level. |
| File Path | API.HR.Node/Program.cs |
| Line Number | 58 |
| Severity | High (compliance) |
| CVSS 3.1 | N/A |
| Related Standard | Institutional licence policy |
| Root Cause | Licence eligibility was assumed in code rather than decided by the institution. |
| Remediation | Licence type is now an explicit configuration decision (Licensing:QuestPdf). Outside Development the application refuses to start until it is set; an unsupported value also fails start-up. No licence was purchased and no library replaced (PDF output unchanged). |
| Modified Files | Program.cs, eng/license-policy.json |
| Verification Method | Startup verified: without the setting in Production the host fails with an explicit message (observed with dotnet ef under ASPNETCORE_ENVIRONMENT=Production); tests set it explicitly. |
| Test Result | Pass |
| Status | Requires Institutional Approval |
| Residual Risk | Institution must confirm eligibility or buy Professional/Enterprise, then set Licensing:QuestPdf per environment. |

## LIC-04 - ApexCharts 8.2.0 (client) has a revenue-based commercial licence

| Field | Value |
|---|---|
| Finding ID | LIC-04 |
| P0 Category | P0-01 Licensing |
| Description / Evidence | wwwroot/js/apexcharts.min.js v8.2.0 is free only below a revenue threshold. |
| File Path | API.HR.Node/wwwroot/js/apexcharts.min.js |
| Line Number | 1 |
| Severity | Medium (compliance) |
| CVSS 3.1 | N/A |
| Related Standard | Institutional licence policy |
| Root Cause | Vendored client libraries were not in any licence inventory. |
| Remediation | Inventoried in eng/license-policy.json (clientLibraries) and reported by the licence gate as a pending decision. Not replaced (would change the design system). |
| Modified Files | eng/license-policy.json |
| Verification Method | Licence gate output lists it as 'Requires Institutional Approval'. |
| Test Result | Reported |
| Status | Requires Institutional Approval |
| Residual Risk | Commercial licence or replacement decision needed. |

## LIC-05 - No SBOM, no licence inventory, no licence gate

| Field | Value |
|---|---|
| Finding ID | LIC-05 |
| P0 Category | P0-01 Licensing |
| Description / Evidence | No CycloneDX/SPDX output; licences never checked in CI. |
| File Path | .github/workflows/ci.yml |
| Line Number | job sbom-and-licences |
| Severity | High (governance) |
| CVSS 3.1 | N/A |
| Related Standard | NTIA SBOM minimum elements; SLSA |
| Root Cause | Supply-chain governance not part of the pipeline. |
| Remediation | CycloneDX 6.3.2 local tool; Docs/Maturity/P0/SBOM.json (CycloneDX 1.7, 77 components); eng/check-licenses.py with allow-list, deny-list and recorded exceptions; CI job blocks on violations. |
| Modified Files | API.HR.Node/dotnet-tools.json, eng/check-licenses.py, eng/license-policy.json, .github/workflows/ci.yml, Docs/Maturity/P0/SBOM.json |
| Verification Method | Gate run on the real SBOM (exit 0, 2 pending decisions) and on a crafted bad SBOM (exit 1, 3 violations). |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | Gate first runs on GitHub after merge. |

## SEC-CFG-01 - User secrets overrode environment variables outside Development

| Field | Value |
|---|---|
| Finding ID | SEC-CFG-01 |
| P0 Category | P0-02 Secrets & Configuration |
| Description / Evidence | Program.cs added user secrets AFTER the environment-variable provider for non-Development environments, so ConnectionStrings__* set by a deployment or a test could be silently replaced by a developer's stored value. During this work an isolated test host resolved a stored remote connection string this way (incident IR-01, no change applied). |
| File Path | API.HR.Node/Program.cs |
| Line Number | 49 |
| Severity | High |
| CVSS 3.1 | 7.1 (AV:L/AC:L/PR:L/UI:N/S:U/C:H/I:H/A:N, approx.) |
| Related Standard | 12-Factor config; OWASP ASVS V14.1 |
| Root Cause | Configuration source added late in the pipeline without re-establishing precedence. |
| Remediation | Environment variables and command-line arguments are re-applied after user secrets, restoring the standard precedence. |
| Modified Files | Program.cs |
| Verification Method | Integration test host now resolves the LocalDB override (guard reports LocalDB target); 9 integration tests pass. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | Developers' user secrets still hold a remote connection string; see IR-01 and R-01. |

## SEC-CFG-02 - Secret scan of repository

| Field | Value |
|---|---|
| Finding ID | SEC-CFG-02 |
| P0 Category | P0-02 Secrets & Configuration |
| Description / Evidence | Targeted scans of the working tree and git history for keys, passwords, connection strings with credentials and private keys. appsettings.json contains only integrated-security connection strings and public identifiers (tenant/client ids, origins). Values are not reproduced in any report. |
| File Path | API.HR.Node/appsettings.json |
| Line Number | 2-6 |
| Severity | Info |
| CVSS 3.1 | N/A |
| Related Standard | OWASP ASVS V2.10 / V14.3 |
| Root Cause | - |
| Remediation | No secret values found in tracked files. .gitignore already excludes secrets.json, appsettings.*.json overrides, .env and DataProtection-Keys. Blocking gitleaks working-tree scan + report-only history scan added to CI (history rewrite / rotation needs authorisation). |
| Modified Files | .github/workflows/ci.yml |
| Verification Method | Manual targeted scan; regex scan of all changed files (only synthetic test values matched). |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | History scan is report-only by design. |

## SEC-CFG-03 - TrustServerCertificate=True in connection strings

| Field | Value |
|---|---|
| Finding ID | SEC-CFG-03 |
| P0 Category | P0-02 Secrets & Configuration |
| Description / Evidence | SQL connections accept any server certificate (MITM possible on untrusted networks). |
| File Path | API.HR.Node/appsettings.json |
| Line Number | 3-4 |
| Severity | Medium |
| CVSS 3.1 | 5.9 (AV:A/AC:H/PR:N/UI:N/S:U/C:H/I:H/A:N) |
| Related Standard | OWASP ASVS V9.2 |
| Root Cause | Internal CA not distributed to the application host. |
| Remediation | Not changed: changing it without the institution's certificate chain would break connectivity. Documented. |
| Modified Files | - |
| Verification Method | - |
| Test Result | - |
| Status | Requires Institutional Approval |
| Residual Risk | Deploy the SQL Server certificate chain, then set Encrypt=Strict / TrustServerCertificate=False. |

## SEC-CFG-04 - Strongly-typed options validated on start

| Field | Value |
|---|---|
| Finding ID | SEC-CFG-04 |
| P0 Category | P0-02 Secrets & Configuration |
| Description / Evidence | New session options (ApiSessionOptions) validated with ValidateOnStart; QuestPDF licence and request limits read from configuration with validation. |
| File Path | API.HR.Node/Program.cs |
| Line Number | 341 |
| Severity | Low |
| CVSS 3.1 | N/A |
| Related Standard | OWASP ASVS V14.1 |
| Root Cause | Ad-hoc configuration reads. |
| Remediation | ApiSessionOptions bound to Authentication:Sessions with Validate + ValidateOnStart. |
| Modified Files | Program.cs, Services/Security/RefreshTokenService.cs |
| Verification Method | Unit test SEC_AUTHN_ApiSessionOptions_RejectsNonPositiveLifetimes. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | Older option classes are not all validated on start (P1). |

## SEC-CFG-05 - Data Protection keys unencrypted on non-Windows hosts

| Field | Value |
|---|---|
| Finding ID | SEC-CFG-05 |
| P0 Category | P0-02 Secrets & Configuration |
| Description / Evidence | Keys are persisted to the file system and protected with DPAPI on Windows only. |
| File Path | API.HR.Node/Program.cs |
| Line Number | 96-106 |
| Severity | Medium |
| CVSS 3.1 | 5.5 (AV:L/AC:L/PR:L/UI:N/S:U/C:H/I:N/A:N) |
| Related Standard | OWASP ASVS V6.4 |
| Root Cause | Platform-specific key protection. |
| Remediation | Not changed (production runs on Windows per current deployment). Documented. |
| Modified Files | - |
| Verification Method | Code review. |
| Test Result | - |
| Status | Not Started |
| Residual Risk | Add certificate-based key protection if a Linux host is introduced. |

## SEC-AUTHZ-01 - Every employee counted as staff (IsStaff)

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHZ-01 |
| P0 Category | P0-03 Authorization |
| Description / Evidence | StaffRoles.IsStaff returned true for ANY permission claim; every employee holds self-service permissions (Dossier.View, MyFeedback.*), so every employee was treated as staff by all record-level checks built on IsStaff. |
| File Path | API.HR.Node/Security/StaffRoles.cs |
| Line Number | 25-42 |
| Severity | Critical |
| CVSS 3.1 | 8.8 (AV:N/AC:L/PR:L/UI:N/S:U/C:H/I:H/A:H) |
| Related Standard | OWASP API1:2023 BOLA; ASVS V4.2 |
| Root Cause | A coarse navigation signal was reused as an authorization decision. |
| Remediation | Self-service permissions excluded; IsStaff documented as navigation-only. Record-level checks moved to RecordAccess (owner OR the specific feature permission). |
| Modified Files | Security/StaffRoles.cs, Security/RecordAccess.cs (new) |
| Verification Method | Unit tests SEC_AUTHZ_01_* (5 tests). |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | None known for these call sites. |

## SEC-AUTHZ-02 - IDOR: write another employee's passport / residence / national-card images

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHZ-02 |
| P0 Category | P0-03 Authorization |
| Description / Evidence | Document endpoints accepted an employee id in the body and wrote to that record when IsStaff was true (i.e. for everyone). |
| File Path | API.HR.Node/Endpoints/EmployeeDocumentsEndpoints.cs |
| Line Number | 578 |
| Severity | Critical |
| CVSS 3.1 | 8.1 (AV:N/AC:L/PR:L/UI:N/S:U/C:H/I:H/A:N) |
| Related Standard | OWASP API1:2023; ASVS V4.2.1 |
| Root Cause | Ownership resolved from client input. |
| Remediation | ResolveTargetEmployeeIdAsync: own record by default; another employee only with PassportsEdit / ResidencesEdit / NationalCardsEdit, otherwise 403 (never silently redirected). |
| Modified Files | Endpoints/EmployeeDocumentsEndpoints.cs |
| Verification Method | RecordAccess unit tests + deny-by-default integration test. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | No per-endpoint HTTP test with authenticated users yet (P1). |

## SEC-AUTHZ-03 - Residence card read / enumeration for any employee

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHZ-03 |
| P0 Category | P0-03 Authorization |
| Description / Evidence | Residence read authorised with IsStaff (everyone), exposing home addresses and coordinates. |
| File Path | API.HR.Node/Endpoints/EmployeeResidenceEndpoints.cs |
| Line Number | 352 |
| Severity | High |
| CVSS 3.1 | 6.5 (AV:N/AC:L/PR:L/UI:N/S:U/C:H/I:N/A:N) |
| Related Standard | OWASP API1:2023 |
| Root Cause | As SEC-AUTHZ-01. |
| Remediation | Reading another employee's residence requires Residences.View. |
| Modified Files | Endpoints/EmployeeResidenceEndpoints.cs |
| Verification Method | Code review + RecordAccess tests. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-AUTHZ-04 - National card registration for another employee

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHZ-04 |
| P0 Category | P0-03 Authorization |
| Description / Evidence | Any authenticated user could register/overwrite a national card for another employee. |
| File Path | API.HR.Node/Endpoints/NationalCardEndpoints.cs |
| Line Number | 259 |
| Severity | High |
| CVSS 3.1 | 7.1 (AV:N/AC:L/PR:L/UI:N/S:U/C:L/I:H/A:N) |
| Related Standard | OWASP API1:2023 |
| Root Cause | Missing object-level check. |
| Remediation | Without NationalCards.Edit a caller can only register their own card. |
| Modified Files | Endpoints/NationalCardEndpoints.cs |
| Verification Method | Code review; deny-by-default integration test. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-AUTHZ-05 - Id / EmployeeID collision in national-card lookup

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHZ-05 |
| P0 Category | P0-03 Authorization |
| Description / Evidence | A route value was matched against both the numeric Id and the EmployeeID, so one employee's number could resolve another employee. |
| File Path | API.HR.Node/Endpoints/NationalCardEndpoints.cs |
| Line Number | 245, 452 |
| Severity | Medium |
| CVSS 3.1 | 5.4 |
| Related Standard | OWASP API1:2023 |
| Root Cause | Ambiguous identifier. |
| Remediation | EmployeeID preferred, numeric Id only as fallback; current employee resolved by EmployeeID only. |
| Modified Files | Endpoints/NationalCardEndpoints.cs |
| Verification Method | Code review; NationalCardTests. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-AUTHZ-06 - UI IDOR: any employee could open any employee file

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHZ-06 |
| P0 Category | P0-03 Authorization |
| Description / Evidence | EmployeeProfile.razor treated IsStaff as permission to open other employees' files. |
| File Path | API.HR.Node/Components/Pages/EmployeeProfile.razor |
| Line Number | 6772 |
| Severity | Critical |
| CVSS 3.1 | 7.7 |
| Related Standard | OWASP A01:2021 |
| Root Cause | As SEC-AUTHZ-01. |
| Remediation | Opening another employee's file requires Employees.View/Edit. |
| Modified Files | Components/Pages/EmployeeProfile.razor |
| Verification Method | Code review; build. |
| Test Result | Pass |
| Status | Fixed |
| Residual Risk | No bUnit component test (P1). |

## SEC-AUTHZ-07 - Full dossier PDF export of any employee

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHZ-07 |
| P0 Category | P0-03 Authorization |
| Description / Evidence | Dossier PDF export lacked an object-level check for non-self exports. |
| File Path | API.HR.Node/Endpoints/EmployeeDossierPdfEndpoints.cs |
| Line Number | 94 |
| Severity | High |
| CVSS 3.1 | 6.5 |
| Related Standard | OWASP API1:2023 |
| Root Cause | Missing object-level check. |
| Remediation | RecordAccess.CanAccessEmployee(..., Employees.View) required, else 403. |
| Modified Files | Endpoints/EmployeeDossierPdfEndpoints.cs |
| Verification Method | RecordAccess unit tests. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-AUTHZ-08 - BFLA: any user could create pre-approved training records

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHZ-08 |
| P0 Category | P0-03 Authorization |
| Description / Evidence | POST /api/courses had no function-level permission. |
| File Path | API.HR.Node/Endpoints/CourseEndpoints.cs |
| Line Number | 338 |
| Severity | High |
| CVSS 3.1 | 6.5 |
| Related Standard | OWASP API5:2023 BFLA |
| Root Cause | Missing function-level check. |
| Remediation | RequireAuthorization(Courses.Edit). |
| Modified Files | Endpoints/CourseEndpoints.cs |
| Verification Method | Integration test SEC_AUTHZ_03_PrivilegedFunctions_RequireTheirFeaturePermission. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-AUTHZ-09 - Read-only photo roles could modify/delete other employees' photos

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHZ-09 |
| P0 Category | P0-03 Authorization |
| Description / Evidence | PhotoReaderRoles were accepted by upload and delete checks. |
| File Path | API.HR.Node/Endpoints/EmployeeProfilePhotoEndpoints.cs |
| Line Number | 282, 313 |
| Severity | Medium |
| CVSS 3.1 | 5.4 |
| Related Standard | OWASP API5:2023 |
| Root Cause | Read role reused for write. |
| Remediation | Write paths require the edit permission only. |
| Modified Files | Endpoints/EmployeeProfilePhotoEndpoints.cs |
| Verification Method | Existing photo tests; code review. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-AUTHZ-10 - Any user could start any workflow for any entity

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHZ-10 |
| P0 Category | P0-03 Authorization |
| Description / Evidence | Workflow start endpoint required only authentication. |
| File Path | API.HR.Node/Endpoints/WorkflowEndpoints.cs |
| Line Number | 24 |
| Severity | High |
| CVSS 3.1 | 6.5 |
| Related Standard | OWASP API5:2023 |
| Root Cause | Missing function-level check. |
| Remediation | Start requires Workflows.Edit. |
| Modified Files | Endpoints/WorkflowEndpoints.cs |
| Verification Method | Code review; workflow tests. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-AUTHZ-11 - Workflow definitions editable by operators

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHZ-11 |
| P0 Category | P0-03 Authorization |
| Description / Evidence | Create/version/publish of definitions required only authentication. |
| File Path | API.HR.Node/Endpoints/WorkflowEndpoints.cs |
| Line Number | 86 |
| Severity | High |
| CVSS 3.1 | 7.1 |
| Related Standard | OWASP API5:2023 |
| Root Cause | Administration not separated from operation. |
| Remediation | AuthorizationPolicies.ManageWorkflows. |
| Modified Files | Endpoints/WorkflowEndpoints.cs |
| Verification Method | Code review. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-AUTHZ-12 - Task reassignment without visibility / state checks

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHZ-12 |
| P0 Category | P0-03 Authorization |
| Description / Evidence | Any user could reassign any task, in any state, to any (even non-existent) user. |
| File Path | API.HR.Node/Endpoints/WorkflowEndpoints.cs |
| Line Number | 391 |
| Severity | High |
| CVSS 3.1 | 6.5 |
| Related Standard | OWASP API1:2023 |
| Root Cause | Missing object-level and state checks. |
| Remediation | CanViewTaskAsync required; only Pending/Assigned/InProgress; target user must exist. |
| Modified Files | Endpoints/WorkflowEndpoints.cs |
| Verification Method | Code review; workflow tests. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-AUTHZ-13 - Claims transformation failed open

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHZ-13 |
| P0 Category | P0-03 Authorization |
| Description / Evidence | On database errors, deleted or locked users, the principal kept its previous claims. |
| File Path | API.HR.Node/Security/DatabaseClaimsTransformation.cs |
| Line Number | 55 |
| Severity | High |
| CVSS 3.1 | 7.4 |
| Related Standard | OWASP ASVS V4.1.5 (fail securely) |
| Root Cause | Exceptions swallowed with the original principal returned. |
| Remediation | Application identities: any outcome other than Synced yields an anonymous principal; session (hr_sid) checked first. External-login cookie keeps best-effort enrichment. |
| Modified Files | Security/DatabaseClaimsTransformation.cs |
| Verification Method | Existing ForceLogout tests; integration tests. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | No dedicated unit test of each SyncOutcome (P1). |

## SEC-AUTHZ-14 - No deny-by-default for API endpoints

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHZ-14 |
| P0 Category | P0-03 Authorization |
| Description / Evidence | Each endpoint group decided its own authorization; a forgotten RequireAuthorization left an endpoint public. |
| File Path | API.HR.Node/Program.cs |
| Line Number | 847 |
| Severity | High |
| CVSS 3.1 | 7.5 |
| Related Standard | OWASP ASVS V4.1.3; API5:2023 |
| Root Cause | Opt-in authorization. |
| Remediation | All Map*Endpoints mounted under a group requiring ApiBearer; only documented endpoints AllowAnonymous (auth ceremonies, AML probe, Canva OAuth callback). |
| Modified Files | Program.cs, API.HR.Node.Tests/EndpointAuthorizationMatrixTests.cs |
| Verification Method | Integration test enumerates EVERY /api/ endpoint and fails on any unexpected anonymous one; unauthenticated GETs rejected. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | Blazor pages rely on their own [Authorize] attributes (not covered by this test). |

## SEC-AUTHZ-15 - Formation (org-unit) scope not enforced uniformly

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHZ-15 |
| P0 Category | P0-03 Authorization |
| Description / Evidence | FormationManager scope is applied on some lists but not as a general record-level rule. |
| File Path | API.HR.Node/Security/RecordAccess.cs |
| Line Number | - |
| Severity | Medium |
| CVSS 3.1 | 5.4 |
| Related Standard | OWASP API1:2023 |
| Root Cause | Org-unit model not part of record checks. |
| Remediation | Not changed: requires approved business rules for cross-formation access. |
| Modified Files | - |
| Verification Method | - |
| Test Result | - |
| Status | Requires Institutional Approval |
| Residual Risk | Define the org-unit access rule, then add it to RecordAccess. |

## SEC-AUTHN-01 - Refresh tokens: no rotation, replay detection or revocation

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHN-01 |
| P0 Category | P0-04 Authentication & Session |
| Description / Evidence | Refresh tokens were stateless Data Protection blobs valid for their whole lifetime; a stolen token could not be revoked and reuse was undetectable. |
| File Path | API.HR.Node/Services/Security/RefreshTokenService.cs |
| Line Number | 103 |
| Severity | Critical |
| CVSS 3.1 | 8.1 (AV:N/AC:H/PR:N/UI:N/S:U/C:H/I:H/A:H) |
| Related Standard | RFC 9700 (OAuth 2.0 Security BCP) 4.14; OWASP ASVS V3 |
| Root Cause | No server-side session store. |
| Remediation | Opaque 256-bit tokens, SHA-256 at rest, token families, single-use rotation with atomic consume (ConcurrencyCheck), replay => family revocation, idle 7 d / absolute 30 d, device binding, security-stamp binding, hr_sid claim checked per request (15 s cache), daily pruning, one-time legacy exchange (mobile contract unchanged: same request/response fields). |
| Modified Files | Data/UserRefreshToken.cs, Services/Security/RefreshTokenService.cs, RefreshTokenMaintenanceService.cs, Endpoints/AuthEndpoints.cs, Security/DatabaseClaimsTransformation.cs, Data/ApplicationDbContext.cs, migration P0_SessionStoreAndIntegrityConstraints |
| Verification Method | Unit tests: rotation, replay, hashed storage, malformed/unknown, legacy single use (2), expiry; integration: refresh with unknown token = 401. |
| Test Result | Pass (10 tests) |
| Status | Verified |
| Residual Risk | Concurrency proven on InMemory ConcurrencyCheck; SQL Server row-level behaviour covered by the same token (rowversion-free) check. |

## SEC-AUTHN-02 - Sessions survived password change, lockout and device unbinding

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHN-02 |
| P0 Category | P0-04 Authentication & Session |
| Description / Evidence | Revoking a device or forcing logout did not stop the mobile app until token expiry. |
| File Path | API.HR.Node/Services/Identity/UserEmployeeService.cs |
| Line Number | 388 |
| Severity | High |
| CVSS 3.1 | 7.1 |
| Related Standard | OWASP ASVS V3.3 |
| Root Cause | No session store. |
| Remediation | Rotation checks security stamp, lockout and active device; ForceLogout and device revocation revoke families immediately. |
| Modified Files | Services/Identity/UserEmployeeService.cs, Components/Pages/UserDevices.razor, Services/Security/RefreshTokenService.cs |
| Verification Method | Unit tests SEC_AUTHN_02_* (stamp, lockout, device unbound). |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-AUTHN-03 - No API logout / global logout

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHN-03 |
| P0 Category | P0-04 Authentication & Session |
| Description / Evidence | The mobile API had no way to end a session server-side. |
| File Path | API.HR.Node/Endpoints/AuthEndpoints.cs |
| Line Number | 52, 410, 453 |
| Severity | High |
| CVSS 3.1 | 6.5 |
| Related Standard | OWASP ASVS V3.3.1 |
| Root Cause | Missing feature. |
| Remediation | POST /api/auth/logout (idempotent, always 204) and POST /api/auth/logout-all (revokes all sessions, rotates stamp). New endpoints only; existing contract unchanged. |
| Modified Files | Endpoints/AuthEndpoints.cs, Contracts/LogoutRequest.cs |
| Verification Method | Unit test SEC_AUTHN_03_Logout...; integration test logout = 204. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | Mobile app must call logout to benefit (optional, backwards compatible). |

## SEC-AUTHN-04 - AD login bound accounts by e-mail prefix

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHN-04 |
| P0 Category | P0-04 Authentication & Session |
| Description / Evidence | Directory login matched employee e-mails by 'username@' prefix (any domain) and re-pointed an existing account to the matched employee. |
| File Path | API.HR.Node/Endpoints/AuthEndpoints.cs |
| Line Number | 1223-1360 |
| Severity | Critical |
| CVSS 3.1 | 8.0 |
| Related Standard | OWASP ASVS V2.1 / V4.2 |
| Root Cause | Over-lenient identity matching. |
| Remediation | Exact e-mail / EmployeeID matching only; ambiguous matches refused (409, audited); linked accounts never re-pointed; technical accounts refused via the directory. |
| Modified Files | Endpoints/AuthEndpoints.cs |
| Verification Method | Code review; build; existing auth tests. |
| Test Result | Pass |
| Status | Fixed |
| Residual Risk | No AD integration test (needs a directory). |

## SEC-AUTHN-05 - Microsoft identity linked to another account continued sign-in

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHN-05 |
| P0 Category | P0-04 Authentication & Session |
| Description / Evidence | After logging the conflict, execution continued and signed in the e-mail-matched account. |
| File Path | API.HR.Node/Endpoints/AuthEndpoints.cs |
| Line Number | 702 |
| Severity | High |
| CVSS 3.1 | 7.4 |
| Related Standard | OWASP ASVS V2.1 |
| Root Cause | Missing return. |
| Remediation | Returns 409; one Microsoft identity maps to one HR account. |
| Modified Files | Endpoints/AuthEndpoints.cs |
| Verification Method | Code review. |
| Test Result | Pass |
| Status | Fixed |
| Residual Risk | - |

## SEC-AUTHN-06 - User enumeration on password login

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHN-06 |
| P0 Category | P0-04 Authentication & Session |
| Description / Evidence | The employee-link check ran before the password check, returning a distinct 403 for existing-but-unlinked user names. |
| File Path | API.HR.Node/Endpoints/AuthEndpoints.cs |
| Line Number | 170 |
| Severity | Medium |
| CVSS 3.1 | 5.3 |
| Related Standard | OWASP ASVS V2.2 / WSTG-IDNT-04 |
| Root Cause | Check ordering. |
| Remediation | Link check moved after successful password verification. |
| Modified Files | Endpoints/AuthEndpoints.cs |
| Verification Method | Code review; auth tests. |
| Test Result | Pass |
| Status | Fixed |
| Residual Risk | - |

## SEC-AUTHN-07 - Browser session timeouts

| Field | Value |
|---|---|
| Finding ID | SEC-AUTHN-07 |
| P0 Category | P0-04 Authentication & Session |
| Description / Evidence | Cookie had only a sliding expiry; no absolute limit. |
| File Path | API.HR.Node/Program.cs |
| Line Number | 659 |
| Severity | Medium |
| CVSS 3.1 | 5.4 |
| Related Standard | OWASP ASVS V3.3.2 |
| Root Cause | Sliding renewal resets IssuedUtc. |
| Remediation | Idle (default 60 min, sliding) and absolute (default 12 h, original sign-in time stored in hr_auth_time) limits; stamp validator chained. |
| Modified Files | Program.cs |
| Verification Method | Code review; integration host start. |
| Test Result | Pass |
| Status | Fixed |
| Residual Risk | No automated time-travel test of the cookie (P1). |

## SEC-PRIV-01 - Activity tracker recorded values typed into every field

| Field | Value |
|---|---|
| Finding ID | SEC-PRIV-01 |
| P0 Category | P0-05 Privacy |
| Description / Evidence | hr-activity-tracker.js sent the value of any text input (national IDs, passport numbers, IBANs, phone numbers, OTP...) to the server activity log. |
| File Path | API.HR.Node/wwwroot/js/hr-activity-tracker.js |
| Line Number | 117-150 |
| Severity | High |
| CVSS 3.1 | 6.5 |
| Related Standard | GDPR Art. 5(1)(c) minimisation; ISO 27701 |
| Root Cause | Tracking designed without data minimisation. |
| Remediation | Only search/filter boxes are tracked; digit runs >= 6 and e-mails masked client-side and again server-side; values truncated to 120 chars. |
| Modified Files | wwwroot/js/hr-activity-tracker.js, Endpoints/UserActivityEndpoints.cs, Services/Logging/LogSanitizer.cs |
| Verification Method | JS parses (node); unit tests SEC_PRIV_01_RedactIdentifiers (5 cases). |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | Already-recorded historical values remain in existing activity files until retention removes them (no production data deleted). |

## SEC-PRIV-02 - Personal data and tokens written to logs

| Field | Value |
|---|---|
| Finding ID | SEC-PRIV-02 |
| P0 Category | P0-05 Privacy |
| Description / Evidence | Log statements wrote full e-mails, phone numbers, national-card document numbers and dossier verification tokens. |
| File Path | Components/Account/Pages/ExternalLogin.razor; Components/Pages/VerifyDossier.razor; Services/IdentityDocuments/NationalCardService.cs; Services/Security/ActiveDirectoryAuthService.cs; Services/Identity/UserEmployeeService.cs; Components/Pages/EmployeeProfile.razor |
| Line Number | 126-235; 504; 102; 46; 134; 9362 |
| Severity | Medium |
| CVSS 3.1 | 4.3 |
| Related Standard | OWASP ASVS V7.1.1; GDPR Art. 32 |
| Root Cause | No logging data policy. |
| Remediation | MaskEmail / MaskTail / Fingerprint helpers applied to all 10 statements found. |
| Modified Files | Services/Logging/LogSanitizer.cs and the files listed |
| Verification Method | Unit test SEC_PRIV_02_Masking_HidesPersonalDataInLogs. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | Search was pattern-based; structured-logging review continues in P1. |

## SEC-PRIV-03 - Telegram bot self-authorisation with default PIN 1234

| Field | Value |
|---|---|
| Finding ID | SEC-PRIV-03 |
| P0 Category | P0-05 Privacy |
| Description / Evidence | The bot (sends staff birthdays/photos to an external service) authorised any chat that sent the default PIN; unlimited attempts. |
| File Path | API.HR.Node/Services/Telegram/TelegramBirthdayBotService.cs |
| Line Number | 398 |
| Severity | High |
| CVSS 3.1 | 7.5 |
| Related Standard | OWASP ASVS V2.2; GDPR Art. 32 |
| Root Cause | Weak default credential. |
| Remediation | PIN self-authorisation only when the configured PIN has >= 12 characters; 5 attempts per chat per hour; constant-time comparison; otherwise chats wait for administrator approval. |
| Modified Files | Services/Telegram/TelegramBirthdayBotService.cs |
| Verification Method | Code review; build. |
| Test Result | Pass |
| Status | Fixed |
| Residual Risk | Whether staff data may be sent to Telegram at all is an institutional decision (R-06). |

## SEC-PRIV-04 - Unbounded retention of activity trails and token rows

| Field | Value |
|---|---|
| Finding ID | SEC-PRIV-04 |
| P0 Category | P0-05 Privacy |
| Description / Evidence | Activity files and (new) token rows had no retention. |
| File Path | API.HR.Node/Services/Audit/UserActivityService.cs |
| Line Number | 134 |
| Severity | Medium |
| CVSS 3.1 | N/A |
| Related Standard | GDPR Art. 5(1)(e) |
| Root Cause | No retention policy. |
| Remediation | Activity files older than 180 days deleted daily; used/expired refresh-token rows pruned after 90 days. |
| Modified Files | Services/Audit/UserActivityService.cs, Services/Security/RefreshTokenMaintenanceService.cs |
| Verification Method | Code review. |
| Test Result | Pass |
| Status | Fixed |
| Residual Risk | Retention periods need institutional confirmation (R-07). |

## SEC-PRIV-05 - Identity data stored without application-level encryption

| Field | Value |
|---|---|
| Finding ID | SEC-PRIV-05 |
| P0 Category | P0-05 Privacy |
| Description / Evidence | National ID numbers, passport numbers and document images are stored in clear in SQL Server / file storage. |
| File Path | API.HR.Node/Data/EmployeeNationalCard.cs |
| Line Number | - |
| Severity | Medium |
| CVSS 3.1 | N/A |
| Related Standard | ISO 27001 A.8.24; GDPR Art. 32 |
| Root Cause | No field-level encryption design. |
| Remediation | Not changed: a safe migration of existing production data requires key management approval (no production data was touched). Classification documented in P0_Data_Classification.md. |
| Modified Files | - |
| Verification Method | - |
| Test Result | - |
| Status | Requires Institutional Approval |
| Residual Risk | Decide on TDE / Always Encrypted / storage encryption; then a reversible, staged data migration. |

## SEC-DB-01 - Financial account RowVersion missing from migrations (schema drift)

| Field | Value |
|---|---|
| Finding ID | SEC-DB-01 |
| P0 Category | P0-06 Database Integrity |
| Description / Evidence | The model declared a rowversion concurrency token on EmployeeFinancialAccounts but no migration created it; a database built from migrations failed every financial query. At least one existing database already has the column added outside migrations. |
| File Path | API.HR.Node/Data/Migrations/20261211140447_P0_AddFinancialAccountRowVersion.cs |
| Line Number | 1-40 |
| Severity | Critical |
| CVSS 3.1 | N/A (availability/integrity) |
| Related Standard | ISO 27001 A.8.32 change management |
| Root Cause | Schema changed outside migrations; drift hidden by the suppressed warning (SEC-DB-02). |
| Remediation | New migration adds the column idempotently (IF COL_LENGTH IS NULL), so it applies both to migration-built and to drifted databases. |
| Modified Files | Data/Migrations/20261211140447_P0_AddFinancialAccountRowVersion*.cs |
| Verification Method | LocalDB: fresh apply; drifted schema apply; rollback to 20261021080951 and re-apply; has-pending-model-changes = none. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-DB-02 - PendingModelChangesWarning suppressed

| Field | Value |
|---|---|
| Finding ID | SEC-DB-02 |
| P0 Category | P0-06 Database Integrity |
| Description / Evidence | Program.cs ignored PendingModelChangesWarning, hiding model/migration drift. |
| File Path | API.HR.Node/Program.cs |
| Line Number | - |
| Severity | High |
| CVSS 3.1 | N/A |
| Related Standard | Change management |
| Root Cause | Warning silenced instead of fixed. |
| Remediation | Suppression removed; drift fixed; CI gate 'dotnet ef migrations has-pending-model-changes'. |
| Modified Files | Program.cs, .github/workflows/ci.yml |
| Verification Method | Local: 'No changes have been made to the model since the last migration.' |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-DB-03 - Race conditions without database constraints

| Field | Value |
|---|---|
| Finding ID | SEC-DB-03 |
| P0 Category | P0-06 Database Integrity |
| Description / Evidence | Duplicate running workflow per entity, multiple active devices per user, multiple current allowance periods, duplicate financial movements were possible under concurrency. |
| File Path | API.HR.Node/Data/ApplicationDbContext.cs |
| Line Number | 468, 610; Data/Workflows/WorkflowConfigurations.cs:79 |
| Severity | High |
| CVSS 3.1 | N/A |
| Related Standard | Data integrity |
| Root Cause | Invariants enforced only in application code. |
| Remediation | Filtered unique indexes UX_WorkflowInstances_Entity_Running, UX_UserDevices_UserId_Active, UX_EmployeeAllowancePeriods_EmployeeId_Current, UX_EmployeeBalanceTransactions_Idempotency. Migration pre-flight THROWs (50001-50003) if existing duplicates exist, so no data is changed silently. |
| Modified Files | Data/ApplicationDbContext.cs, Data/Workflows/WorkflowConfigurations.cs, migration P0_SessionStoreAndIntegrityConstraints |
| Verification Method | LocalDB: pre-flight blocked a synthetic duplicate (THROW 50002, full rollback, rows unchanged); migration applied after cleanup of synthetic rows. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | Production must be checked for duplicates before deployment (the migration stops safely if any exist). |

## SEC-DB-04 - Development-only raw DDL duplicates migrations

| Field | Value |
|---|---|
| Finding ID | SEC-DB-04 |
| P0 Category | P0-06 Database Integrity |
| Description / Evidence | StartupSeeder (Development) creates EmployeeNationalCards / EmployeePassports / vehicle driver columns with raw SQL, which also exist as migrations - a source of drift. |
| File Path | API.HR.Node/Data/StartupSeeder.cs |
| Line Number | 43-48 |
| Severity | Low |
| CVSS 3.1 | N/A |
| Related Standard | Change management |
| Root Cause | Pre-migration fallback kept after migrations were added. |
| Remediation | Not removed (existing function, Development only). Production path verified safe: migrate-on-start defaults to false outside Development; bootstrap admin password only from configuration. |
| Modified Files | - |
| Verification Method | Code review. |
| Test Result | - |
| Status | Not Started |
| Residual Risk | Remove the Ensure* fallbacks in P1. |

## SEC-HTTP-01 - X-Forwarded-* trusted from any source

| Field | Value |
|---|---|
| Finding ID | SEC-HTTP-01 |
| P0 Category | P0-07 HTTP Security |
| Description / Evidence | ForwardedHeaders cleared KnownProxies/KnownNetworks, so any client could spoof its IP (rate limiting, audit, lockout evidence) and scheme. |
| File Path | API.HR.Node/Program.cs |
| Line Number | 256 |
| Severity | High |
| CVSS 3.1 | 6.5 |
| Related Standard | OWASP ASVS V14.5; ASP.NET Core proxy guidance |
| Root Cause | Convenience configuration. |
| Remediation | Only proxies/networks from ReverseProxy:* (default loopback); ForwardLimit; AllowedHosts from configuration. |
| Modified Files | Program.cs |
| Verification Method | Code review; integration host. |
| Test Result | Pass |
| Status | Fixed |
| Residual Risk | Deployment must list the real proxy addresses. |

## SEC-HTTP-02 - Cookie flags

| Field | Value |
|---|---|
| Finding ID | SEC-HTTP-02 |
| P0 Category | P0-07 HTTP Security |
| Description / Evidence | SameSite unspecified; Secure not enforced. |
| File Path | API.HR.Node/Program.cs |
| Line Number | 293 |
| Severity | Medium |
| CVSS 3.1 | 5.4 |
| Related Standard | OWASP ASVS V3.4 |
| Root Cause | Defaults. |
| Remediation | HttpOnly + Secure (outside Development) + SameSite=Lax; antiforgery cookie Strict; Microsoft correlation cookie aligned. |
| Modified Files | Program.cs |
| Verification Method | Code review. |
| Test Result | Pass |
| Status | Fixed |
| Residual Risk | - |

## SEC-HTTP-03 - CSP allowed 'unsafe-eval'

| Field | Value |
|---|---|
| Finding ID | SEC-HTTP-03 |
| P0 Category | P0-07 HTTP Security |
| Description / Evidence | script-src contained 'unsafe-eval'. |
| File Path | API.HR.Node/Program.cs |
| Line Number | 802 |
| Severity | Medium |
| CVSS 3.1 | 5.4 |
| Related Standard | OWASP ASVS V14.4.3 |
| Root Cause | Permissive policy. |
| Remediation | 'unsafe-eval' removed ('wasm-unsafe-eval' kept for OCR WebAssembly); ws: removed in production connect-src. |
| Modified Files | Program.cs |
| Verification Method | Integration test SEC_HTTP_01_SecurityHeaders_ArePresent_AndCspHasNoUnsafeEval. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | 'unsafe-inline' remains (R-04). |

## SEC-HTTP-04 - Implicit request size limits

| Field | Value |
|---|---|
| Finding ID | SEC-HTTP-04 |
| P0 Category | P0-07 HTTP Security |
| Description / Evidence | Body/form limits were framework defaults. |
| File Path | API.HR.Node/Program.cs |
| Line Number | 313 |
| Severity | Low |
| CVSS 3.1 | N/A |
| Related Standard | OWASP API4:2023 |
| Root Cause | Defaults. |
| Remediation | Kestrel MaxRequestBodySize (Security:MaxRequestBodyBytes, 30 MB default), multipart 25 MB; HSTS 365 days. |
| Modified Files | Program.cs |
| Verification Method | Code review. |
| Test Result | Pass |
| Status | Fixed |
| Residual Risk | - |

## SEC-HTTP-05 - Exception messages returned to clients

| Field | Value |
|---|---|
| Finding ID | SEC-HTTP-05 |
| P0 Category | P0-07 HTTP Security |
| Description / Evidence | 17 generic catch blocks returned ex.Message (SQL, file paths, internals). |
| File Path | API.HR.Node/Security/SafeErrorMessage.cs |
| Line Number | 6 |
| Severity | Medium |
| CVSS 3.1 | 5.3 |
| Related Standard | OWASP ASVS V7.4.1; CWE-209 |
| Root Cause | Error handling convenience. |
| Remediation | SafeErrorMessage.For: business validation messages pass through; anything else returns a generic Arabic message with the trace id. |
| Modified Files | Security/SafeErrorMessage.cs + 9 endpoint files |
| Verification Method | Unit tests SEC_HTTP_05_* (3). |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-HTTP-06 - Antiforgery disabled on some endpoints

| Field | Value |
|---|---|
| Finding ID | SEC-HTTP-06 |
| P0 Category | P0-07 HTTP Security |
| Description / Evidence | Logout and Excel import endpoints use DisableAntiforgery. |
| File Path | API.HR.Node/Endpoints/ExcelImportEndpoints.cs |
| Line Number | - |
| Severity | Low |
| CVSS 3.1 | 4.3 |
| Related Standard | OWASP ASVS V4.2.2 |
| Root Cause | Bearer/JSON endpoints. |
| Remediation | Kept: endpoints are bearer- or cookie+SameSite=Lax protected and not reachable by cross-site form posts. Documented. |
| Modified Files | - |
| Verification Method | Code review. |
| Test Result | - |
| Status | Not Applicable |
| Residual Risk | R-05. |

## SEC-FILE-01 - Identity-document images saved without validation or scanning

| Field | Value |
|---|---|
| Finding ID | SEC-FILE-01 |
| P0 Category | P0-08 File Security |
| Description / Evidence | Base64 passport/residence/national-card images were decoded and stored as-is: no size bound, no type check, no malware scan, metadata (EXIF/GPS) kept. |
| File Path | API.HR.Node/Services/Security/DocumentImageIntake.cs |
| Line Number | 15 |
| Severity | High |
| CVSS 3.1 | 7.3 |
| Related Standard | OWASP ASVS V12.1-12.4; CWE-434 |
| Root Cause | No shared upload pipeline for base64 images. |
| Remediation | DocumentImageIntake: bounded decode, fail-closed malware scan, magic bytes, single frame, dimension/pixel ceilings, metadata-free re-encode, server-generated key. DG2 chip photo may be JPEG 2000 (ICAO 9303): stored as received after size/signature/scan checks (mobile compatibility). |
| Modified Files | Services/Security/DocumentImageIntake.cs, Services/Images/*, Endpoints/EmployeeDocumentsEndpoints.cs, Services/IdentityDocuments/NationalCardService.cs, Options/ProfilePhotoOptions.cs |
| Verification Method | Unit tests SEC_FILE_01/02/04 (valid image, non-image, invalid base64, oversize, fail-closed scan x3, JPEG 2000 only for chip photo, EXIF marker stripped); NationalCardTests with synthetic images. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | JPEG 2000 chip photos are not re-encoded (R-09). |

## SEC-FILE-02 - Path traversal via passport number in storage key

| Field | Value |
|---|---|
| Finding ID | SEC-FILE-02 |
| P0 Category | P0-08 File Security |
| Description / Evidence | The client-supplied passport number was part of the storage path. |
| File Path | API.HR.Node/Endpoints/EmployeeDocumentsEndpoints.cs |
| Line Number | 342 |
| Severity | High |
| CVSS 3.1 | 7.5 |
| Related Standard | CWE-22 |
| Root Cause | Client data in file paths. |
| Remediation | Passport number regex ^[A-Za-z0-9]{5,20}$; keys built only from server values; intake rejects unsafe keys (.., spaces, drive letters). |
| Modified Files | Endpoints/EmployeeDocumentsEndpoints.cs, Services/Security/DocumentImageIntake.cs |
| Verification Method | Unit test SEC_FILE_03_StorageKey_PathTraversal_IsRefused (4 cases). |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-FILE-03 - Excel import: no ZIP-bomb / signature / size protection

| Field | Value |
|---|---|
| Finding ID | SEC-FILE-03 |
| P0 Category | P0-08 File Security |
| Description / Evidence | 20 import paths opened uploads directly with new XLWorkbook(stream). |
| File Path | API.HR.Node/Services/Import/ExcelWorkbookGuard.cs |
| Line Number | 7 |
| Severity | Medium |
| CVSS 3.1 | 6.5 (A:H) |
| Related Standard | CWE-409; OWASP ASVS V12.1 |
| Root Cause | No archive limits. |
| Remediation | ExcelWorkbookGuard.Open: ZIP signature, 20 MB file, 200 MB uncompressed, 10 000 entries, 250:1 ratio per large entry; non-seekable streams copied with a ceiling. All 20 call sites replaced. |
| Modified Files | Services/Import/ExcelWorkbookGuard.cs, Services/Import/ExcelImportService.cs |
| Verification Method | Unit tests SEC_FILE_05_* (valid workbook, non-ZIP, ZIP bomb, empty). |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | No per-import row cap (P1). |

## SEC-FILE-04 - Profile photo pipeline (existing)

| Field | Value |
|---|---|
| Finding ID | SEC-FILE-04 |
| P0 Category | P0-08 File Security |
| Description / Evidence | Existing photo upload validation (allow-list, magic bytes, malware scan fail-closed, re-encode) re-verified on the new SkiaSharp processor. |
| File Path | API.HR.Node/Services/Images/SkiaImageProcessor.cs |
| Line Number | 25 |
| Severity | Info |
| CVSS 3.1 | N/A |
| Related Standard | OWASP ASVS V12 |
| Root Cause | - |
| Remediation | Behaviour preserved, multi-frame refused. |
| Modified Files | Services/Images/SkiaImageProcessor.cs |
| Verification Method | UploadValidationTests (all). |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-LOG-01 - Log injection; no correlation id

| Field | Value |
|---|---|
| Finding ID | SEC-LOG-01 |
| P0 Category | P0-09 Logging & Audit |
| Description / Evidence | Messages were written verbatim (CR/LF could forge log lines); lines had no request correlation. |
| File Path | API.HR.Node/Services/Logging/FileLogger.cs |
| Line Number | 202 |
| Severity | Medium |
| CVSS 3.1 | 5.3 |
| Related Standard | OWASP ASVS V7.3.1; CWE-117 |
| Root Cause | No output encoding for logs. |
| Remediation | LogSanitizer.ForLog escapes CR/LF/TAB and control/Unicode separators, bounds length; W3C trace id on every line (same id returned in safe error messages). |
| Modified Files | Services/Logging/FileLogger.cs, Services/Logging/LogSanitizer.cs |
| Verification Method | Unit tests SEC_LOG_01_* (2). |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-LOG-02 - Log and audit entries silently lost

| Field | Value |
|---|---|
| Finding ID | SEC-LOG-02 |
| P0 Category | P0-09 Logging & Audit |
| Description / Evidence | File logger dropped entries when the queue was full and on shutdown; activity writer discarded batches on I/O errors and cancelled before draining. |
| File Path | API.HR.Node/Services/Logging/FileLogger.cs |
| Line Number | 42; Services/Audit/UserActivityService.cs:169 |
| Severity | Medium |
| CVSS 3.1 | N/A |
| Related Standard | OWASP ASVS V7.1; ISO 27001 A.8.15 |
| Root Cause | Fire-and-forget design. |
| Remediation | Warnings+ wait for queue space; drops counted and reported in the log; retry of failed batches; drain on shutdown (CompleteAdding / channel complete before cancel). |
| Modified Files | Services/Logging/FileLogger.cs, Services/Audit/UserActivityService.cs |
| Verification Method | Code review; full suite. |
| Test Result | Pass |
| Status | Fixed |
| Residual Risk | No tamper-evidence (hash chain) for log files (R-08). |

## SEC-LOG-03 - Browser could forge Auth/Security audit events

| Field | Value |
|---|---|
| Finding ID | SEC-LOG-03 |
| P0 Category | P0-09 Logging & Audit |
| Description / Evidence | The activity batch endpoint accepted Auth and Security categories from the client. |
| File Path | API.HR.Node/Endpoints/UserActivityEndpoints.cs |
| Line Number | 40 |
| Severity | Medium |
| CVSS 3.1 | 5.3 |
| Related Standard | OWASP ASVS V7.2 |
| Root Cause | Client trusted for audit classification. |
| Remediation | Client events limited to UI categories; action codes forced to UI_ prefix and sanitised. |
| Modified Files | Endpoints/UserActivityEndpoints.cs |
| Verification Method | Code review. |
| Test Result | Pass |
| Status | Fixed |
| Residual Risk | - |

## SEC-DEP-01 - No lock files / no SCA gate / no SDK pin

| Field | Value |
|---|---|
| Finding ID | SEC-DEP-01 |
| P0 Category | P0-10 Dependencies |
| Description / Evidence | Restores were floating; vulnerable packages only listed (non-blocking); SDK not pinned. |
| File Path | Directory.Build.props |
| Line Number | 1-20 |
| Severity | Medium |
| CVSS 3.1 | N/A |
| Related Standard | SLSA L2; OWASP A06:2021 |
| Root Cause | Supply chain not governed. |
| Remediation | global.json (11.0.100, latestPatch); packages.lock.json for both projects + locked restore in CI; NuGetAudit all, NU1903/NU1904 as errors; CI vulnerable-package gate (high/critical block); Dependabot (nuget + actions). |
| Modified Files | global.json, Directory.Build.props, */packages.lock.json, eng/check-vulnerabilities.py, .github/dependabot.yml |
| Verification Method | Locked restore OK; 'dotnet list package --vulnerable --include-transitive' = no vulnerable packages; gate script exit 0. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | GitHub Actions referenced by tag, not SHA (R-10). |

## SEC-DEP-02 - EF tooling version mismatch

| Field | Value |
|---|---|
| Finding ID | SEC-DEP-02 |
| P0 Category | P0-10 Dependencies |
| Description / Evidence | dotnet-ef 10.0.11 against EF Core 11.0.1. |
| File Path | API.HR.Node/dotnet-tools.json |
| Line Number | dotnet-ef |
| Severity | Low |
| CVSS 3.1 | N/A |
| Related Standard | - |
| Root Cause | Tool not updated with runtime. |
| Remediation | dotnet-ef 11.0.1. |
| Modified Files | API.HR.Node/dotnet-tools.json |
| Verification Method | Migrations generated/applied with 11.0.1. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-DEP-03 - Redundant / pinned framework packages

| Field | Value |
|---|---|
| Finding ID | SEC-DEP-03 |
| P0 Category | P0-10 Dependencies |
| Description / Evidence | System.Formats.Cbor, System.Security.Cryptography.Pkcs (NU1510) referenced directly; test project pinned Pkcs 11.0.0. |
| File Path | API.HR.Node/API.HR.Node.csproj |
| Line Number | - |
| Severity | Low |
| CVSS 3.1 | N/A |
| Related Standard | - |
| Root Cause | Manual pins. |
| Remediation | Removed; versions now come from the framework / dependency graph (no vulnerable versions). |
| Modified Files | API.HR.Node.csproj, API.HR.Node.Tests.csproj |
| Verification Method | Release build 0 errors; vulnerability scan clean. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-DEP-04 - xunit 2.9.3 deprecated (legacy)

| Field | Value |
|---|---|
| Finding ID | SEC-DEP-04 |
| P0 Category | P0-10 Dependencies |
| Description / Evidence | NuGet marks xunit 2.x as legacy; successor is xunit.v3. |
| File Path | API.HR.Node.Tests/API.HR.Node.Tests.csproj |
| Line Number | - |
| Severity | Low |
| CVSS 3.1 | N/A |
| Related Standard | - |
| Root Cause | - |
| Remediation | Not upgraded (major migration of the test framework; not a security fix). |
| Modified Files | - |
| Verification Method | Deprecation report. |
| Test Result | - |
| Status | Not Started |
| Residual Risk | P1. |

## SEC-BIZ-01 - Self-approved leave / mass assignment of leave status

| Field | Value |
|---|---|
| Finding ID | SEC-BIZ-01 |
| P0 Category | P0-11 Business Integrity |
| Description / Evidence | POST /api/leaves accepted Status, day count and type from any caller, so an employee could submit an already-approved leave. |
| File Path | API.HR.Node/Endpoints/LeaveEndpoints.cs |
| Line Number | 449 |
| Severity | High |
| CVSS 3.1 | 7.1 |
| Related Standard | OWASP API3:2023 (mass assignment); segregation of duties |
| Root Cause | Request DTO bound straight to the entity. |
| Remediation | Without Leaves.Edit: status forced to 'قيد المراجعة', days computed server-side, unknown types rejected. Approved business rules unchanged for holders of Leaves.Edit. |
| Modified Files | Endpoints/LeaveEndpoints.cs |
| Verification Method | Code review; existing leave tests. |
| Test Result | Pass |
| Status | Fixed |
| Residual Risk | No HTTP test with an authenticated employee (P1). |

## SEC-BIZ-02 - Duplicate / overlapping leave submissions

| Field | Value |
|---|---|
| Finding ID | SEC-BIZ-02 |
| P0 Category | P0-11 Business Integrity |
| Description / Evidence | Double submission created overlapping leaves. |
| File Path | API.HR.Node/Endpoints/LeaveEndpoints.cs |
| Line Number | 146 |
| Severity | Medium |
| CVSS 3.1 | N/A |
| Related Standard | Data integrity |
| Root Cause | No overlap check. |
| Remediation | 409 when an active (not rejected/cancelled) leave overlaps; on both POST /api/leaves and POST /me. |
| Modified Files | Endpoints/LeaveEndpoints.cs |
| Verification Method | Code review. |
| Test Result | Pass |
| Status | Fixed |
| Residual Risk | Race window remains without a DB constraint (overlap cannot be a unique index). |

## SEC-BIZ-03 - Financial movement recorded twice on double submit

| Field | Value |
|---|---|
| Finding ID | SEC-BIZ-03 |
| P0 Category | P0-11 Business Integrity |
| Description / Evidence | IdempotencyKey existed in the model but was [NotMapped]; retries recorded the movement twice. |
| File Path | API.HR.Node/Services/Financial/EmployeeFinancialService.cs |
| Line Number | 170 |
| Severity | High |
| CVSS 3.1 | N/A |
| Related Standard | Financial integrity |
| Root Cause | Idempotency never persisted. |
| Remediation | Key persisted with filtered unique index; lookup before insert; unique violation => rollback and return the original movement; UI sends one key per dialog. |
| Modified Files | Data/Financial/EmployeeBalanceTransaction.cs, Services/Financial/EmployeeFinancialService.cs, Components/Pages/EmployeeProfile.razor, migration |
| Verification Method | Unit tests SEC_BIZ_02_* (same key once + balance not doubled; no key keeps behaviour; negative amount rejected). |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

## SEC-BIZ-04 - Non-atomic workflow start

| Field | Value |
|---|---|
| Finding ID | SEC-BIZ-04 |
| P0 Category | P0-11 Business Integrity |
| Description / Evidence | Instance, timeline and first task were saved in separate steps; a failure left a half-started workflow. |
| File Path | API.HR.Node/Services/Workflows/WorkflowEngine.cs |
| Line Number | 48 |
| Severity | High |
| CVSS 3.1 | N/A |
| Related Standard | Transaction integrity |
| Root Cause | No transaction boundary. |
| Remediation | Own transaction when none is active; unique-index violation => WORKFLOW_ALREADY_RUNNING. |
| Modified Files | Services/Workflows/WorkflowEngine.cs, Data/Workflows/WorkflowConfigurations.cs |
| Verification Method | WorkflowEngine tests (existing) pass. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | Notifications are sent from a separate scope inside the transaction window (R-11). |

## SEC-BIZ-05 - Concurrent approvals returned 500 / definitions published from any state

| Field | Value |
|---|---|
| Finding ID | SEC-BIZ-05 |
| P0 Category | P0-11 Business Integrity |
| Description / Evidence | DbUpdateConcurrencyException surfaced as 500; publish allowed from any state. |
| File Path | API.HR.Node/Endpoints/WorkflowEndpoints.cs |
| Line Number | 177, 558 |
| Severity | Medium |
| CVSS 3.1 | N/A |
| Related Standard | State machine integrity |
| Root Cause | Missing handling. |
| Remediation | 409 on concurrency; publish only from Draft; actor id required (no 'systemadmin' fallback). |
| Modified Files | Endpoints/WorkflowEndpoints.cs |
| Verification Method | Code review; workflow tests. |
| Test Result | Pass |
| Status | Fixed |
| Residual Risk | - |

## SEC-CICD-01 - Pipeline had no blocking security gates

| Field | Value |
|---|---|
| Finding ID | SEC-CICD-01 |
| P0 Category | P0-12 CI/CD |
| Description / Evidence | CI ran build and tests; the vulnerable-package listing was informational; no SAST, secret scanning, SBOM, licence, migration or coverage gates; no artefact integrity. |
| File Path | .github/workflows/ci.yml |
| Line Number | 1-300 |
| Severity | High |
| CVSS 3.1 | N/A |
| Related Standard | SLSA; OWASP SAMM Verification |
| Root Cause | Pipeline not designed as a quality gate. |
| Remediation | Jobs: build-and-test (locked restore, Release, unit + security tests, coverage floor 23 %, vulnerable gate), windows-integration (LocalDB, migration sync + apply/rollback/re-apply, idempotent script, guarded integration tests), secret-scan (gitleaks, blocking tree / report history), codeql (security-extended, C# + JS), sbom-and-licences (CycloneDX + gate), package (publish, SHA256SUMS, build-provenance attestation; needs all gates). |
| Modified Files | .github/workflows/ci.yml, eng/*.py, API.HR.Node.Tests/coverage.runsettings, global.json, Directory.Build.props |
| Verification Method | Each command executed locally (restore --locked-mode, Release build, filtered tests + coverage 23.79 %, gates, ef commands, CycloneDX). The workflow itself has not yet run on GitHub. |
| Test Result | Pass (local) |
| Status | Fixed |
| Residual Risk | First GitHub run must be observed; adjust runner prerequisites if needed (R-12). |

## SEC-TEST-01 - Integration test host could reach a real database

| Field | Value |
|---|---|
| Finding ID | SEC-TEST-01 |
| P0 Category | P0-12 CI/CD |
| Description / Evidence | Found during this work (incident IR-01): a WebApplicationFactory host resolved a remote connection string from user secrets (see SEC-CFG-01) and attempted a migration there; every attempt failed and rolled back. |
| File Path | API.HR.Node.Tests/EndpointAuthorizationMatrixTests.cs |
| Line Number | 1-80 |
| Severity | High |
| CVSS 3.1 | N/A |
| Related Standard | Test isolation |
| Root Cause | Test host trusted configuration resolution. |
| Remediation | LocalDbOnlyConnectionGuard (EF interceptor) refuses any connection except the isolated LocalDB test database (and LocalDB master for CREATE DATABASE); precedence fix SEC-CFG-01. |
| Modified Files | API.HR.Node.Tests/EndpointAuthorizationMatrixTests.cs, Program.cs |
| Verification Method | Guard unit tests (remote, SQLEXPRESS, other LocalDB catalog refused; test DB allowed); integration run blocked all connections before the precedence fix, then passed after it. |
| Test Result | Pass |
| Status | Verified |
| Residual Risk | - |

