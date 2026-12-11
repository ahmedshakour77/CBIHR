# Database Isolation — Test Results (FC-01 §2.8)

Run: 2026-12-11, Release build, .NET SDK 11.0.100 (global.json).
Negative tests use synthetic connection strings only — **no test opens a network
connection** (the validator is pure parsing; the interceptor tests throw before
`Open` would run).

## Acceptance tests — `DatabaseConnectionPolicyTests` (29 tests, all PASS)

| # | Required acceptance test | Result |
|---|---|---|
| 1 | Reject external SQL server | PASS |
| 2 | Reject wrong database name | PASS |
| 3 | Reject unauthorized SQL instance (same host, other instance name) | PASS |
| 4 | Reject connection-string override (AttachDBFilename) | PASS |
| 5 | Reject production database access from Testing (allowlist mismatch) | PASS |
| 6 | Reject automatic migration in Production | PASS |
| 7 | Reject unapproved failover server | PASS |
| 8 | Reject direct unauthorized connections (guard interceptor, sync + async paths — connection never leaves `Closed`) | PASS |
| 9 | No fallback connection on failure (explicit re-configuration is the only way through) | PASS |
| 10 | Approved synthetic connection passes | PASS |
| 11 | Testing/Staging without a declared allowlist rejected | PASS |
| 12 | Enforced allowlist with empty entries fails closed | PASS |
| 13 | Inline SQL credentials rejected | PASS |
| 14 | Excessive Connect Timeout rejected | PASS |
| 15 | System catalog blocked in Production (even with creation flag) | PASS |
| 16 | Unparseable connection string rejected | PASS |
| 17 | Production rejects `Encrypt=false` (FC-04) | PASS |
| 18 | Production rejects `TrustServerCertificate=true` without override (FC-04) | PASS |
| 19 | Certificate override requires explicit flag; encryption override impossible | PASS |
| 20 | Schema-changing operations blocked in Production/Testing/Staging (5 operations × 3 environments) | PASS |

## Pipeline verification

| Gate | Result |
|---|---|
| Full unit + security suite (CI filter) | **432/432 PASS** |
| Integration suite (LocalDB, guard enforced) incl. migration apply/rollback/re-apply on the disposable CI database | **31/31 PASS** |
| `dotnet ef migrations has-pending-model-changes` (EF 11.0.1 tools, matching runtime) | clean — no model drift |
| Coverage | 25.10 % lines (7001/27889), floor 23 % → PASS |

## Bypass analysis (why no programmatic path exists)

1. **Startup**: the single resolved connection string is validated before any
   `DbContext` registration; violation ⇒ process refuses to start.
2. **Open time**: every EF connection (context, factory, migrations, background
   services) passes the `DatabaseConnectionGuardInterceptor` on sync and async
   opens; violation ⇒ exception before any network I/O.
3. **Environment**: Testing/Staging cannot even configure an unrestricted
   connection (mandatory allowlist), so a developer user-secret or env var can
   only point at the declared test database.
4. **Fixture**: integration tests carry a second, independent guard
   (`LocalDbOnlyConnectionGuard`) plus a hard post-boot check of the resolved
   connection string.

## Residual notes

- `check_instances.ps1` (ops script) probes SQL instances with a 3-second
  read-only connectivity check; it targets operator-approved hosts only and is
  not part of the application runtime path.
- EF Core 11's **sync** `Migrate()` reports a false-positive pending-changes
  against the older snapshot (async path and design-time
  `has-pending-model-changes` agree the model is clean — verified with matching
  tool/runtime versions). Application code uses the async path; the CI
  model-drift gate is the authority. Documented as known tooling behaviour, not
  application drift.
