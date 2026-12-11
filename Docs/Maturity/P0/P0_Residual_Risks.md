# P0 Residual Risks and Exceptions

## Incident record

### IR-01 - Test host connected to a remote database (2026-12-11, during P0 work)

| Field | Value |
|---|---|
| What happened | While adding HTTP-level integration tests, the test host (`WebApplicationFactory`, environment "Testing") was configured to use LocalDB through environment variables. `Program.cs` loaded **user secrets after environment variables** outside Development, and this machine's user-secrets store overrides `ConnectionStrings:liveDB` with a **remote SQL Server database**. The host therefore resolved that remote database and ran `MigrateAsync` against it. |
| Impact (from the application log; the remote database was not contacted again to check) | 9 attempts (one per test). Each attempt took EF's migration lock and executed a single statement, `ALTER TABLE [EmployeeFinancialAccounts] ADD [RowVersion] rowversion NOT NULL`, which **failed** because the column already exists there. EF wraps each migration in a transaction, so **no schema or data change was applied**. Seeding and hosted services never ran, because start-up stopped at the migration. |
| What it revealed | (1) The configuration precedence defect SEC-CFG-01. (2) The remote database already carries the RowVersion column outside migrations, so the original P0 migration would have failed on deployment; it was made idempotent (SEC-DB-01). |
| Corrective actions | Precedence fixed (environment variables and command line re-applied after user secrets). `LocalDbOnlyConnectionGuard` refuses any connection except the isolated LocalDB test database. Guard unit tests added. The integration test was quarantined until both fixes were in place. |
| Recommended follow-up (institution) | The owner of the remote database may review its SQL Server error log or audit for the failed `ALTER TABLE` statements at about 14:31 UTC and confirm that nothing changed. Developers should avoid storing production connection strings in user secrets on shared machines. |

## Residual risks

| ID | Risk | Related finding | Likelihood / impact | Owner decision needed | Recommended treatment |
|---|---|---|---|---|---|
| R-01 | Production-capable connection strings stored in developer user secrets | SEC-CFG-01, IR-01 | Medium / High | Yes (IT security) | Remove from developer machines; use per-environment secret stores |
| R-02 | QuestPDF licence eligibility unconfirmed; production start-up now **requires** `Licensing:QuestPdf` | LIC-03 | High / Medium (compliance; deployment blocked until set) | **Yes** | Confirm eligibility or buy a licence; set the value per environment |
| R-03 | Aggregate employee statistics visible to every authenticated user | Matrix | Low / Low | Yes | Keep (mobile compatibility) or restrict to a permission |
| R-04 | CSP still allows `'unsafe-inline'` for scripts | SEC-HTTP-03 | Low / Medium | No | Move inline scripts to files / nonces (P1) |
| R-05 | Antiforgery disabled on bearer/JSON endpoints (logout, Excel import) | SEC-HTTP-06 | Low / Low | No | Accepted: SameSite=Lax cookies and bearer authentication |
| R-06 | Staff personal data sent to an external service (Telegram) | SEC-PRIV-03 | Medium / Medium | **Yes** (data protection officer) | Approve or disable the bot; keep a strong PIN and admin approval |
| R-07 | Retention periods (activity 180 days, logs 30 days, tokens 90 days) not formally approved; no retention for HR records | SEC-PRIV-04 | Medium / Low | **Yes** | Approve the periods in the records-management policy |
| R-08 | Log files have no tamper evidence | SEC-LOG-02 | Low / Medium | No | Ship logs to a central append-only store / SIEM (P1) |
| R-09 | JPEG 2000 chip photos (DG2) are stored as received (scanned and size/signature-checked, not re-encoded) | SEC-FILE-01 | Low / Low | No | Add a JPEG 2000 decoder for re-encoding if the mobile app is confirmed to send JP2 |
| R-10 | GitHub Actions referenced by version tag, not commit SHA | SEC-DEP-01 | Low / Medium | No | Pin to SHAs (Dependabot keeps them current) |
| R-11 | Workflow notifications are created from a separate scope during the start transaction window | SEC-BIZ-04 | Low / Low | No | Outbox pattern (P1) |
| R-12 | CI pipeline not yet executed on GitHub | SEC-CICD-01 | Medium / Medium | No | Observe the first run; fix runner prerequisites (LocalDB, docker) if needed |
| R-13 | SQL connections trust any server certificate | SEC-CFG-03 | Low / High | **Yes** (infrastructure) | Distribute the internal CA; set `Encrypt=Strict` |
| R-14 | No field-level encryption of identity data | SEC-PRIV-05 | Low / High | **Yes** | Decide TDE / Always Encrypted; staged reversible migration |
| R-15 | Org-unit (formation) scope not a general record-level rule | SEC-AUTHZ-15 | Medium / Medium | **Yes** (business rule) | Define the rule, then add it to `RecordAccess` |
| R-16 | Data Protection keys unprotected on non-Windows hosts | SEC-CFG-05 | Low / High | No | Certificate-based protection before any Linux deployment |
| R-17 | Development-only raw DDL can recreate drift on developer databases | SEC-DB-04 | Low / Low | No | Remove the `Ensure*` fallbacks (P1) |
| R-18 | No authenticated per-role HTTP tests or bUnit tests for UI record checks; coverage 23.79 % | Testing | Medium / Medium | No | Extend the integration harness (P1) |
| R-19 | Leave overlap check has a small race window (no database constraint possible for ranges) | SEC-BIZ-02 | Low / Low | No | Serializable check or application lock (P1) |
| R-20 | Production databases may already contain duplicates that the new unique indexes forbid | SEC-DB-03 | Unknown / Medium | No | The migration stops safely (THROW 50001-50003) and changes nothing; resolve duplicates with HR before re-running |
| R-21 | Historical activity files may contain typed values collected before P0 | SEC-PRIV-01 | Medium / Medium | **Yes** | Purge early, or let the 180-day retention remove them (no data deleted in P0) |

## Exceptions requiring institutional approval (summary)

LIC-03 (QuestPDF), LIC-04 (ApexCharts), SEC-CFG-03 (SQL certificate trust), SEC-PRIV-05 (encryption at rest), SEC-AUTHZ-15 (org-unit access rule). Also R-06 (Telegram), R-07 (retention), R-21 (purging historical activity data).
