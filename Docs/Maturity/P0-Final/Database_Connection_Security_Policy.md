# Database Connection Security Policy (FC-01 / FC-04)

Date: 2026-12-11 · Status: Implemented, tested, enforced at startup and at every connection open.

## 1. Central policy: `DatabaseSecurityOptions`

Bound from the `DatabaseSecurity` configuration section, validated with
`ValidateOnStart()` (`Program.cs`).

```json
{
  "DatabaseSecurity": {
    "EnforceAllowlist": false,
    "AllowExternalServers": false,
    "AllowedServer": "",
    "AllowedDatabase": "",
    "AllowTestAccessToProduction": false,
    "AllowAutomaticMigrations": false,
    "AllowAutomaticDatabaseCreation": false,
    "AllowUnvalidatedCertificates": false,
    "ConnectionTimeoutSeconds": 30
  }
}
```

Server/database names are **never guessed**: the template ships with empty
allowlist entries, and an enforced allowlist with an empty entry fails closed.
Each environment declares its own values (Development ships an explicit
localhost allowlist in `appsettings.Development.json`; Testing MUST declare one
or the application refuses to start).

## 2. Connection-string validation — `DatabaseConnectionValidator`

Pure, synchronous parsing via `SqlConnectionStringBuilder` (never opens a
network connection → fully unit-testable). Rejects:

| Check | Rejection |
|---|---|
| Parse | unparseable / ambiguous connection strings |
| Credentials | any inline `User Id`/`Password`; only integrated / AD authentication |
| AttachDBFilename / context connection / Network Library | file-attached or rerouted storage |
| Enforced allowlist | DataSource ≠ `AllowedServer`, InitialCatalog ≠ `AllowedDatabase`, empty allowlist entries |
| FailoverPartner | any failover endpoint other than the allowed server |
| System catalogs | `master/model/msdb/tempdb` unless an approved DB-creation flow (never in Production) |
| Environment | Testing/Staging **must** declare an approved database; uncontrolled test connections are impossible |
| **FC-04 Certificates (Production)** | `Encrypt=false`, or `TrustServerCertificate=true` without the explicit institutional override `AllowUnvalidatedCertificates` |
| Timeout | `Connect Timeout` above the policy cap (or unlimited) |

**Fail-closed, no fallback**: `Program.cs` validates the single resolved
connection string at startup and refuses to boot on violation; there is no
alternate connection string anywhere in the codebase.

## 3. Centralized guard — `DatabaseConnectionGuardInterceptor`

EF Core `DbConnectionInterceptor` registered on **both** the `DbContext` and the
`IDbContextFactory` registrations; it re-validates every physical open on the
synchronous **and** asynchronous paths. Because every EF operation — DbContext,
factory, background services, hosted services, migrations, imports, audit
writes — funnels through `DbConnection.Open/OpenAsync`, no programmatic path can
bypass the policy. Defense in depth: startup validation (configuration time) +
interceptor (open time).

## 4. Configuration precedence

Order: `appsettings.json` → `appsettings.{Environment}.json` → UserSecrets →
EnvironmentVariables → CommandLine (env vars and command line re-applied after
user secrets outside Development, P0-02/SEC-CFG-05). The **resolved** connection
string is validated against the policy, so no single source (user secrets
included) can redirect the application to an unapproved server. Unused
connection string (`ApplicationDbContext`) removed; no connection strings exist
in the test project (the integration factory supplies an isolated LocalDB
string through environment variables only).

## 5. Testing environment isolation

- `Testing`/`Staging` require `EnforceAllowlist=true` with declared
  `AllowedServer`/`AllowedDatabase` — a test host with a stray developer
  connection string now **fails closed at startup** (the IR-01 incident class).
- The integration fixture declares its disposable LocalDB database through the
  same policy and additionally keeps the belt-and-suspenders
  `LocalDbOnlyConnectionGuard`.
- Tests that do not need SQL Server use EF InMemory + synthetic data. No CI step
  connects to anything but the runner's own LocalDB.

## 6. Migration safety — `DatabaseMaintenanceGuard`

`Migrate/MigrateAsync/EnsureCreated/EnsureDeleted/DropDatabase` are forbidden in
Production and Testing and require an explicit opt-in even in Development.
Startup migration in Testing is additionally gated on ALL of:
`Database:MigrateOnStartup=true` + `AllowAutomaticMigrations=true` +
`EnforceAllowlist=true` + `AllowAutomaticDatabaseCreation=true` — the exact
combination the isolated-test-database fixture sets. Production migrations run
only through the approved deployment procedure; the CI pipeline generates a
reviewable idempotent SQL script artefact. No migration was executed against the
real database during this work (the notification-dedup migration is a reviewed
artefact; EF tooling ran design-time).

## 7. Network protection (deployment requirements — need infrastructure approval)

- Outbound firewall: the app server may reach the SQL Server instance only
  (TCP 1433 to the approved host); no other outbound SQL.
- SQL Server: force encryption; certificate from an internal/trusted CA (see
  FC-04 below); disable shared-memory for remote; IPsec/VLAN isolation between
  app and DB subnets.
- Accounts (least privilege):
  - **Runtime account** (`aml\svc-hrnode` or similar): `db_datareader`,
    `db_datawriter`, `EXECUTE` on stored procedures only. No `DDL`,
    no `db_owner`, no `CREATE DATABASE`.
  - **Migration account** (dedicated SQL login, certificate-thumbprint
    restricted): `db_owner` on the one application database, used exclusively by
    the deployment pipeline.
  - The bootstrap admin's password comes from configuration only
    (`ADMIN_INITIAL_PASSWORD`), never from code.

## 8. SQL Server certificate validation (FC-04)

- Production validator enforcement: `Encrypt=true` + certificate chain and
  hostname validation (`TrustServerCertificate=false`) are mandatory.
- There is **no** automatic downgrade path: a certificate problem fails the
  connection; it is never "fixed" by disabling validation.
- `AllowUnvalidatedCertificates=true` exists only as an explicit, reviewable
  institutional override and never disables encryption itself.
- **Conditional**: production deployment requires a CA-issued certificate whose
  SAN matches the SQL Server hostname, installed per
  `Production_Deployment_Checklist.md`. Verification against the live server was
  NOT performed in this task (prohibited); this remains a deployment-time item.

## Evidence

29 validator/guard acceptance tests in
`API.HR.Node.Tests/DatabaseConnectionPolicyTests.cs` (all synthetic, no network),
plus `LocalDbOnlyConnectionGuardTests`, plus the CI **database connection
isolation gate** step. See `Database_Isolation_Test_Results.md`.
