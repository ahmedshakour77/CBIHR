# Production Deployment Checklist

Items requiring real server/infrastructure access or institutional approval.
**None of these were executed in P0-Final** (prohibited); the code gates fail
closed until they are done.

## 1. Database connection security (FC-01 / FC-04)

- [ ] Confirm `DatabaseSecurity:EnforceAllowlist=true` (mandatory in all environments; startup fails closed if false).
- [ ] Set `AllowedServer` = the exact SQL Server instance name, `AllowedDatabase`
      = the production database name.
- [ ] Keep `AllowExternalServers=false`, `AllowTestAccessToProduction=false`,
      `AllowAutomaticMigrations=false`, `AllowAutomaticDatabaseCreation=false`,
      `AllowUnvalidatedCertificates=false` (all prohibited in Production).
- [ ] **Certificate (FC-04, blocking for encrypted connections)**: provision a
      CA-issued certificate whose SAN matches the SQL Server hostname; install on
      the SQL Server instance; set `Force Encryption`; verify the chain from the
      app server. Then set the production connection string to
      `Encrypt=true;TrustServerCertificate=false` (host name validation is on by
      default). `AllowUnvalidatedCertificates` is permanently rejected in Production.
- [ ] Remove `TrustServerCertificate=True` from any remaining operator tooling
      connection strings (dev LocalDB usage may keep it).

## 2. Network

- [ ] Outbound firewall on the app server: allow TCP 1433 to the SQL host only;
      deny all other outbound SQL.
- [ ] SQL Server reachable only from the app subnet/VLAN; no public endpoint.
- [ ] Reverse proxy (if used): add its IPs to `ReverseProxy:KnownProxies`.

## 3. Accounts (least privilege)

- [ ] Create the runtime account (Windows authentication): `db_datareader` +
      `db_datawriter` + `EXECUTE` on the HR database; verify it CANNOT run DDL,
      create databases, or alter schema (negative test each).
- [ ] Create the dedicated migration account (SQL login allowed only from the
      deployment runner's IP, certificate/password in the pipeline vault):
      `db_owner` on the HR database only.
- [ ] Rotate `ADMIN_INITIAL_PASSWORD` (bootstrap admin) into the deployment
      vault; never commit it.

## 4. Migrations

- [ ] Apply schema changes ONLY via the approved pipeline: generate the
      idempotent script artefact (CI already produces
      `artifacts/migrations/migrate-idempotent.sql`), have it reviewed, execute
      with the migration account during the deployment window.
- [ ] Confirm the app starts with `Database:MigrateOnStartup` unset/absent in
      Production (default = no automatic migration outside Development).

## 5. Data protection

- [ ] Enable **TDE** on the HR database (decision SEC-PRIV-05): take a pre-change
      backup, enable TDE, verify backup/restore round-trip and a performance
      baseline. Rollback = restore the pre-change backup.
- [ ] Protect the DataProtection key folder (`App_Data/DataProtection-Keys`)
      with filesystem ACLs (service account only). On any future Linux host,
      replace DPAPI key protection with an X.509 certificate (SEC-CFG-05).
- [ ] Review the 180-day activity retention and 30-day app-log retention
      against the institution's schedule.

## 6. External services

- [ ] Telegram stays disabled (`ExternalServices:TelegramEnabled` absent/false)
      unless the institution approves employee-data sharing; approval record
      required.
- [ ] Canva/Microsoft: confirm client secrets live only in the deployment vault.

## 7. Signing / supply chain

- [ ] Confirm `Licensing:QuestPdf` reflects the licence the institution actually
      holds (Community/Professional/Enterprise) — required outside Development
      or the app refuses to start (by design).

## 8. Pre-go-live smoke checks

- [ ] App starts only against the allow-listed server (deliberately wrong
      `ConnectionStrings__liveDB` in a staging slot → startup must fail closed).
- [ ] Login, passkey login, dossier export, one import — all audited in the
      Security activity trail.
- [ ] Verify `UserActivityService.VerifyTrail()` returns valid chains for the
      first production day files.
