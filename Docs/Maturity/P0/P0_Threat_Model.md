# P0 Threat Model (STRIDE)

## System context

```
 Employees / HR staff ──HTTPS── [Reverse proxy] ──► API.HR.Node (Kestrel)
   (browser: Blazor Server)                         ├─ Blazor UI (cookie: Identity.Application)
 Mobile app (Flutter) ──HTTPS── same ──────────────► ├─ Minimal APIs (Bearer access token + rotating refresh token)
                                                    ├─ EF Core ──► SQL Server (HR data, Identity, sessions)
                                                    ├─ File storage (photos, identity documents)
                                                    ├─ Malware scanner (Windows Defender / ClamAV)
                                                    ├─ AD (LDAP), Microsoft Entra ID, FIDO2
                                                    └─ External: Telegram bot, Canva, Google Fonts
```

Trust boundaries: (1) Internet/intranet ↔ proxy, (2) proxy ↔ application, (3) application ↔ SQL Server, (4) application ↔ file storage, (5) application ↔ external services, (6) CI/CD ↔ production artefact.

Assets: identity documents and biometrics, national identifiers, financial balances, personal HR data, credentials and sessions, audit trail, the build artefact.

## Threats, controls and status

| # | STRIDE | Threat | Control after P0 | Finding | Status |
|---|---|---|---|---|---|
| T1 | Elevation | Employee reads/writes another employee's records (IDOR/BOLA) | `RecordAccess`, IsStaff no longer a gate, deny-by-default | SEC-AUTHZ-01..07 | Mitigated |
| T2 | Elevation | Ordinary user calls privileged functions (BFLA) | Feature-permission policies on course/workflow/admin endpoints | SEC-AUTHZ-08..12 | Mitigated |
| T3 | Elevation | Forgotten `RequireAuthorization` exposes an endpoint | Deny-by-default group + test over all endpoints | SEC-AUTHZ-14 | Mitigated |
| T4 | Spoofing | Stolen refresh token used indefinitely | Rotation, replay ⇒ family revocation, hash at rest, idle/absolute limits | SEC-AUTHN-01 | Mitigated |
| T5 | Spoofing | Session survives password change / lockout / device loss | Stamp, lockout and device binding checked on refresh; `hr_sid` checked per request; force logout revokes | SEC-AUTHN-02/03 | Mitigated |
| T6 | Spoofing | Directory account bound to another person's employee record | Exact matching, no re-pointing, ambiguity refused | SEC-AUTHN-04/05 | Mitigated |
| T7 | Information disclosure | User enumeration via login responses | Link check after password | SEC-AUTHN-06 | Mitigated |
| T8 | Spoofing / Repudiation | Client IP spoofed through X-Forwarded-For (evades rate limits, falsifies audit) | Trusted proxies only | SEC-HTTP-01 | Mitigated (deployment must list proxies) |
| T9 | Tampering | Malicious file (polyglot, malware, decompression bomb) via document images | Intake: bound, scan fail-closed, signature, frame/pixel limits, re-encode | SEC-FILE-01 | Mitigated (JPEG 2000 chip photos not re-encoded, R-09) |
| T10 | Tampering | Path traversal through client values in storage keys | Server-generated keys, strict validation | SEC-FILE-02 | Mitigated |
| T11 | Denial of service | ZIP/XML bomb in Excel import | Archive guard | SEC-FILE-03 | Mitigated |
| T12 | Information disclosure | Internal exception details returned to clients | `SafeErrorMessage` + trace id | SEC-HTTP-05 | Mitigated |
| T13 | Information disclosure | Personal data captured by UI tracking or written to logs | Tracker minimised, masking | SEC-PRIV-01/02 | Mitigated |
| T14 | Information disclosure | Staff data reachable through the Telegram bot with a default PIN | Strong-PIN requirement, attempt limit, admin approval | SEC-PRIV-03 | Partially mitigated (R-06) |
| T15 | Repudiation | Forged or lost audit/log entries | Server-only security events, log-injection neutralised, no silent drops, trace ids | SEC-LOG-01..03 | Mitigated (no tamper evidence, R-08) |
| T16 | Tampering | Double submit / race creates duplicate financial movement, workflow, allowance or device | Persisted idempotency key, filtered unique indexes, transactions, 409 on concurrency | SEC-BIZ-*, SEC-DB-03 | Mitigated |
| T17 | Elevation | Employee self-approves leave via mass assignment | Server-owned status for non-editors | SEC-BIZ-01 | Mitigated |
| T18 | Tampering | Schema drift breaks integrity or availability after deployment | Idempotent drift migration, pending-model gate, pre-flight duplicate checks | SEC-DB-01..03 | Mitigated |
| T19 | Tampering | Vulnerable or unlicensed dependency enters the build | Lock files, NuGet audit (high/critical fail), vulnerable gate, SBOM, licence gate, Dependabot | SEC-DEP-*, LIC-* | Mitigated (actions not SHA-pinned, R-10) |
| T20 | Tampering | Tampered build artefact | SHA256SUMS + build provenance attestation | SEC-CICD-01 | Mitigated after first pipeline run |
| T21 | Information disclosure | Secrets committed to the repository | gitleaks blocking (tree) / report (history) | SEC-CFG-02 | Mitigated |
| T22 | Information disclosure | MITM between application and SQL Server | `TrustServerCertificate=True` | SEC-CFG-03 | **Open** - Requires Institutional Approval |
| T23 | Information disclosure | Database or backup theft exposes identity data | No field-level encryption | SEC-PRIV-05 | **Open** - Requires Institutional Approval |
| T24 | Tampering (XSS) | Script injection executes in the Blazor page | CSP without `'unsafe-eval'`; Blazor output encoding | SEC-HTTP-03 | Partially mitigated (`'unsafe-inline'` remains, R-04) |
| T25 | Elevation | Configuration resolves unintended connection strings (user secrets over environment) | Precedence fixed; test host connection guard | SEC-CFG-01, SEC-TEST-01 | Mitigated |
