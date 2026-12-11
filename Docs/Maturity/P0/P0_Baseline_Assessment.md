# P0 Baseline Assessment

Date: 2026-12-11. Scope: repository `API.HR.Node` (solution `API.HR.Node.slnx`): `API.HR.Node` (ASP.NET Core 11, Blazor Server, Minimal APIs, EF Core 11, SQL Server, ASP.NET Identity, AD / Microsoft / Passkey sign-in) and `API.HR.Node.Tests` (xUnit, Moq, FluentAssertions).

The baseline was captured **before any P0 change**, on the developer's working tree (which already contained uncommitted work; it was preserved).

## 1. Build and test baseline

| Item | Baseline | Evidence |
|---|---|---|
| Release build | Succeeded, 0 errors, 217 warnings, 41 s | `dotnet build -c Release` (log kept in the session scratchpad) |
| Tests | 307 passed, 0 failed | `dotnet test` |
| Integration tests (real HTTP pipeline) | None | no `WebApplicationFactory` usage |
| Coverage collection | Not configured | no coverlet collector |
| `dotnet list package --vulnerable --include-transitive` | No known vulnerable packages | run at baseline |
| Model vs migrations | **Drift**: `PendingModelChangesWarning` was suppressed in `Program.cs`; the model had a `rowversion` on `EmployeeFinancialAccounts` that no migration created | `dotnet ef migrations has-pending-model-changes` after removing the suppression |

## 2. Technology and dependency inventory (baseline)

| Package | Version | Licence | Observation |
|---|---|---|---|
| SixLabors.ImageSharp | 4.1.4 | Six Labors Split (commercial above USD 1M revenue) | build-time licence check **bypassed** by an empty target in `Directory.Build.targets` |
| QuestPDF | 2026.9.2 | QuestPDF Community / commercial | `LicenseType.Community` hard-coded |
| FluentAssertions (tests) | 8.11.0 | Xceed commercial | test-only, still a licence obligation |
| ClosedXML | 0.105.1 | MIT | Excel imports opened without archive limits |
| Fido2 | 4.3.3 | MIT | passkeys |
| QRCoder | 1.9.0 | MIT | |
| Swashbuckle.AspNetCore | 11.0.1 | MIT | |
| Microsoft.EntityFrameworkCore.* | 11.0.1 | MIT | `dotnet-ef` tool 10.0.11 (mismatch) |
| System.Formats.Cbor, System.Security.Cryptography.Pkcs | 11.0.1 | MIT | NU1510: redundant direct references |
| xunit | 2.9.3 | Apache-2.0 | marked legacy (successor xunit.v3) |
| ApexCharts (client, vendored) | 8.2.0 | Community / commercial by revenue | not inventoried |
| Leaflet / html2pdf.js / tesseract.js (client) | 1.9.4 / bundle / bundle | BSD-2 / MIT / Apache-2.0 | not inventoried |

No lock files, no `global.json`, no SBOM, no licence gate.

## 3. CI/CD baseline

`.github/workflows/ci.yml`: restore, Release build, tests (Linux), Windows Defender test (Windows), and `dotnet list package --vulnerable` **without failing the build**. No SAST, no secret scanning, no SBOM, no licence check, no migration validation, no coverage, no artefact integrity.

## 4. Security posture discovered (summary)

Full details, with the 16 required fields, are in `P0_Security_Findings.md`.

| Area | Baseline observation |
|---|---|
| Authorization | `StaffRoles.IsStaff` returned true for **any** permission claim, and every employee holds self-service permissions, so every record-level check based on it was open to every employee: identity documents (write), residence (read), national cards, the UI employee file and dossier PDF export. Course creation, workflow start/definitions/reassignment were missing function-level checks. No deny-by-default. Claims transformation failed open. |
| Authentication / session | Refresh tokens were stateless Data Protection blobs: no rotation, replay detection or revocation; ForceLogout and device unbinding did not end mobile sessions; no API logout. AD login matched e-mails by user-name prefix and could re-point an account to another employee; user enumeration through check ordering. |
| HTTP | Forwarded headers accepted from any source; cookie SameSite unspecified; CSP allowed `'unsafe-eval'`; exception messages returned to clients in 17 places. |
| Files | Identity-document images (base64) stored without size bound, type check, malware scan or metadata stripping; client passport number used in a storage path; Excel imports without ZIP-bomb protection. |
| Privacy | Activity tracker sent values typed into any text field (identifiers, IBANs, OTPs) to the server; PII and tokens in logs; Telegram bot self-authorisation with default PIN `1234`; no retention for activity trails. |
| Logging | Log injection possible; no correlation id; entries dropped silently on queue overflow and shutdown; browser could submit Auth/Security audit events. |
| Database | Schema drift hidden by the suppressed warning (financial queries fail on a migration-built database); invariants (one running workflow per entity, one active device, one current allowance period, idempotent financial movements) enforced only in code. |
| Business integrity | Employees could submit already-approved leave (mass assignment); duplicate/overlapping leave; financial idempotency key not persisted; workflow start not atomic; concurrency conflicts surfaced as 500. |
| Secrets | Targeted scans found no secret values in tracked files (values are never reproduced in these documents). `TrustServerCertificate=True` in connection strings. |

## 5. Constraints observed during remediation

- No production data was changed and no production database was used intentionally. One unintended connection occurred from a test host during this work; it is recorded transparently as incident IR-01 in `P0_Residual_Risks.md` (no change applied).
- No git history rewrite, no key rotation, no licence purchase.
- No business rule changed without evidence of a defect; mobile API request/response contracts preserved (new endpoints only added).
- All tests use synthetic data.
