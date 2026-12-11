# P0-Final Closure — Baseline

Date: 2026-12-11 · Scope: P0-Final Closure (FC-01 … FC-10)
Product: API.HR.Node — .NET 11, Blazor Server, EF Core 11, Microsoft SQL Server

## Starting point

This closure builds on the committed P0 pack (`Docs/Maturity/P0/`), whose verified
state was: 65 security findings recorded (40 Verified, 16 Fixed), 367 tests passing,
coverage floor 23 %, zero critical findings left open, 5 findings awaiting
institutional decisions (LIC-03 QuestPDF, LIC-04 ApexCharts, SEC-CFG-03
TrustServerCertificate, SEC-AUTHZ-15 org-unit access rule, SEC-PRIV-05 encryption at
rest) and 3 not started (SEC-CFG-05, SEC-DB-04, SEC-DEP-04).

> Note on reference figures: the task quoted "Original 48.04 % / After P0 58.20 % /
> Direct code 61.59 %". The committed assessment in this repository
> (`P0_Maturity_Assessment.md`) records **48.04 % (reference SMI) → 63.56 % SMI /
> 64.37 % direct code** after P0; 58.20 and 61.59 appear nowhere in the repository.
> This closure therefore anchors on the committed methodology and reports both the
> original comparable indicator and the adjusted (exclusion) indicator from it.
> See `P0_Final_Maturity_Assessment.md`.

## What P0-Final adds (all implemented and tested, not just recommended)

| Task | Deliverable (code) |
|---|---|
| FC-01 Database isolation | `Security/Database/DatabaseSecurityOptions.cs`, `DatabaseConnectionValidator.cs`, `DatabaseConnectionGuardInterceptor.cs`, `DatabaseMaintenanceGuard.cs`; startup fail-closed validation + `ValidateOnStart`; Testing/Staging mandatory allowlist; gated startup migrations |
| FC-02 Authorization | `AdministrativeScopeAuthorizationService` + `AdministrativeScopeOptions` + `AdministrativeUnitScopeResolver`; `RecordAccess` façade; civil-data role check replaced by permission authority; test-only auth scheme (`TestAuthenticationHandler`) enabling positive-path integration tests |
| FC-03 Data protection | `Services/Security/SensitiveDataMasking.cs`; field-level national-ID masking on cross-record civil-data reads; sensitive-read audit events (`NATIONAL_CARD_VIEW`, `PASSPORT_VIEW`) |
| FC-04 Certificate validation | Enforced in `DatabaseConnectionValidator` (Production: `Encrypt=true`, `TrustServerCertificate=false` fail-closed; override requires explicit institutional flag) |
| FC-05 External services | `Options/ExternalServiceSecurityOptions.cs`; Telegram master switch (default OFF), token encrypted at rest (DataProtection), configured MicrosoftGraph named client |
| FC-06 CSP | All hand-written inline scripts moved to files; inline `onclick` replaced by delegated listener; CSP report endpoint (`POST /api/csp-report`) + `Reporting-Endpoints` header + `report-uri`/`report-to`; remaining exceptions documented |
| FC-07 Sessions | `IsSessionActiveUncachedAsync` (authoritative, cache-free) + `RequireFreshSession` endpoint filter on sensitive operations; revocation already evicts the session cache — now covered by tests |
| FC-08 Audit integrity | `ActivityLogChain` tamper-evident hash chaining on the user-activity trail; fail-safe direct write when the queue is full (was: silent drop); queue-full security alert; chain survives restarts; legacy lines never rewritten |
| FC-09 Quality gates | CI: actions pinned to commit SHAs; CodeQL **severity** gate (`eng/check-codeql.py`); gitleaks **history delta** gate (`eng/check-gitleaks-history.py`); database connection isolation gate step |
| FC-10 Transaction safety | Financial idempotency keys now reject different-content reuse (`FINANCIAL_IDEMPOTENCY_MISMATCH`); leave creation overlap check made atomic (SERIALIZABLE + in-transaction re-check + fail-closed conflict, deadlock-safe); notification dedup key + filtered unique index + idempotent insert (migration `P0Final_NotificationDedup`) |

## Hard constraints honored

- No connection to any database other than the approved isolated LocalDB test database.
- No migrations or SQL executed against the real database (the new migration is a
  reviewed artefact only; EF tools ran design-time).
- No production data touched; all test data synthetic.
- QuestPDF / ApexCharts: explicitly excluded per project owner (see the maturity
  document for the arithmetic); no functionality removed or changed.
- No business rules changed; no features removed.
