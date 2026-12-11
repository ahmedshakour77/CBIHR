# P0-Final — Test Results

Run date: 2026-12-11 · Machine: dev workstation (Windows), .NET SDK 11.0.100
(global.json) · All test data synthetic. AI/test tooling touched ONLY the
approved isolated LocalDB test database — never the production database.

## Totals

| Suite | Filter | Result |
|---|---|---|
| Full suite (all categories) | — | **459 passed / 0 failed / 0 skipped** |
| Unit + security regression (CI Linux filter) | `Category!=Integration` (−Defender probe) | 432 passed / 0 failed |
| Integration + guards + Defender (CI Windows filter) | `Category=Integration\|LocalDbOnlyConnectionGuard\|Defender_FindEngine` | 31 passed / 0 failed |
| Release build | — | 0 errors (warnings unchanged in class; no new suppressions) |
| Locked restore | `dotnet restore --locked-mode` | OK |
| Coverage | `eng/check-coverage.py` | **25.10 %** lines (7001/27889), floor 23 % → PASS (was 23.79 %) |

## New tests added in P0-Final (92)

| File | Tests | Covers |
|---|---|---|
| `DatabaseConnectionPolicyTests` | 29 | FC-01 acceptance matrix (§2.8) + FC-04 certificate enforcement |
| `AdministrativeScopeServiceTests` | 13 | FC-02 role matrix, escalation prevention, unit scoping |
| `AuthenticatedAuthorizationTests` | 13 | FC-02 positive-path pipeline verification with real seeded identities |
| `SessionRevocationConcurrencyTests` | 7 | FC-07 cache/revocation consistency, fresh-session filter |
| `AuditLogChainTests` | 7 | FC-08 tamper detection, fail-safe queue handling, restart continuity |
| `TransactionSafetyTests` | 5 | FC-10 idempotency mismatch, notification dedup |
| `TransactionConcurrencyIntegrationTests` | 2 | FC-10 atomic leave guard under true concurrency (3× stable) |
| `ExternalServicePolicyTests` | 4 | FC-05 Telegram default-off, token encryption at rest |
| `SensitiveDataMaskingTests` | 6 | FC-03 masking semantics |
| `CspReportingIntegrationTests` | 2 | FC-06 hardened headers + report endpoint |
| `P0SecurityRegressionTests` (extended) | — | existing 47 kept green unchanged |

## Verification details

- Migration validation on the disposable CI database: fresh apply, rollback to
  `20261021080951_AddDriverToEmployeeVehicles`, re-apply — all pass; the new
  `P0Final_NotificationDedup` migration is included in that cycle.
- `dotnet ef migrations has-pending-model-changes` (EF 11.0.1 tools): clean.
- Negative policy tests perform **no network I/O** (pure parsing / pre-open
  interception), satisfying "negative tests must not open a real connection".
- No test was disabled, skipped, weakened or deleted to make the suite green.

## Known pre-existing issue (NOT a P0-Final regression)

`GET /Account/Login` returns 500 inside the **Testing** host (verified identical
at pre-P0-Final `HEAD` via worktree comparison). The API auth flows
(`/api/auth/**`, passkeys, AD/Microsoft) are unaffected and covered. Root cause
is a Testing-host prerendering issue predating this work; recorded in
`P0_Final_Residual_Risks.md` for a separate fix.
