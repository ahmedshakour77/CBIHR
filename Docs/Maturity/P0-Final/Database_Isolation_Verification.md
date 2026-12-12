# Database Isolation Verification (Zero-Tolerance)

Date: 2026-12-13.

## 1. Mandatory Policy Enforcement Across All Environments

All database connections in `API.HR.Node` are governed by `DatabaseSecurityOptions`, `DatabaseConnectionValidator`, `DatabaseConnectionGuardInterceptor`, `DatabaseMaintenanceGuard`, and startup validation in `Program.cs`.

### Enforced Controls

| Control | Implementation | Verification |
|---|---|---|
| Independent trusted policy separation | `TrustedDatabasePolicyProvider` loads `App_Data/Security/trusted-database-policy.json` separately from `IConfiguration` (`appsettings*.json`, env vars, user secrets, CLI args). Missing policy in Production or conflicting overrides fail closed at startup. | `DatabaseConnectionPolicyTests.Simultaneous_override_of_connection_string_and_allowlist_is_rejected_by_trusted_policy`, `Missing_trusted_policy_file_in_production_is_rejected`, `Command_line_and_user_secrets_override_of_trusted_policy_is_rejected` |
| Mandatory allowlist in all environments | `DatabaseSecurityOptions.EnforceAllowlist` defaults to `true`; `DatabaseSecurityOptions.Validate` and `DatabaseConnectionValidator.Validate` reject `EnforceAllowlist == false` in `Production`, `Development`, `Testing`, `Staging`, and any custom environment. | `DatabaseConnectionPolicyTests.Disabled_allowlist_is_rejected_in_every_environment` |
| Raw ADO.NET connection guard | `DatabaseConnectionValidator.CreateValidatedConnection` validates connection strings before constructing `SqlConnection`. | `DatabaseConnectionPolicyTests.CreateValidatedConnection_blocks_unauthorized_raw_adonet_connection` |
| Non-empty server & database required | `DatabaseSecurityOptions.Validate` and `DatabaseConnectionValidator.Validate` fail closed when `AllowedServer` or `AllowedDatabase` is empty or whitespace. | `DatabaseConnectionPolicyTests.Enforced_allowlist_with_empty_entries_fails_closed` |
| No connection-string fallback | `Program.cs` requires `ConnectionStrings:liveDB` explicitly and throws `InvalidOperationException` if missing/empty; automatic fallback to `DefaultConnection` was removed. | `Program.cs` lines 666-670 |
| Prohibited override/expansion flags | `AllowExternalServers` and `AllowTestAccessToProduction` are permanently rejected by both `DatabaseSecurityOptions.Validate` and `DatabaseConnectionValidator.Validate`. | `DatabaseConnectionPolicyTests.External_servers_and_test_to_production_flags_are_permanently_prohibited` |
| Redirection & credential injection blocked | Rejects inline SQL credentials, non-integrated auth, `AttachDBFilename`, `User Instance=True`, `Network Library`, `Context Connection`, and unapproved `FailoverPartner`. | `DatabaseConnectionPolicyTests` |
| Production strictness | `Production` rejects `AllowAutomaticMigrations=true`, `AllowAutomaticDatabaseCreation=true`, `AllowUnvalidatedCertificates=true`, `Encrypt=False`, and `TrustServerCertificate=True`. | `DatabaseConnectionPolicyTests.Production_rejects_*` |
| Pre-network interception (sync + async) | `DatabaseConnectionGuardInterceptor` validates `ConnectionString` in `ConnectionOpening` and `ConnectionOpeningAsync` on both `AddDbContext` and `AddDbContextFactory` before any network I/O. | `DatabaseConnectionPolicyTests.Guard_interceptor_blocks_disallowed_connection_*` |
| Removal of unguarded DDL probe script | Deleted `API.HR.Node/check_instances.ps1`, which probed multiple SQL instances and executed raw `ALTER TABLE` statements. | File removed from repository |
| System catalog (`master`) restriction | `master` is rejected in `Production` unconditionally, and only permitted in non-Production when `AllowAutomaticDatabaseCreation=true` for EF `CREATE DATABASE`. | `DatabaseConnectionPolicyTests.System_catalog_is_blocked_even_with_creation_flag_in_production` |
| `appsettings.json` baseline | Updated `API.HR.Node/appsettings.json` to `EnforceAllowlist: true`, `AllowedServer: "localhost"`, `AllowedDatabase: "API_HR_Node"`, `AllowExternalServers: false`, `AllowTestAccessToProduction: false`, `AllowUnvalidatedCertificates: false`. | `API.HR.Node/appsettings.json` |

## 2. Configuration & Override Resistance

Because .NET `IConfiguration` merges `appsettings.json`, environment-specific JSON, user secrets, environment variables, and command-line arguments, any override attempting to:
- point `ConnectionStrings:liveDB` at an unauthorized server or database,
- set `DatabaseSecurity:EnforceAllowlist=false`,
- clear `AllowedServer` or `AllowedDatabase`, or
- enable `AllowExternalServers`, `AllowTestAccessToProduction`, `AllowAutomaticMigrations`, `AllowAutomaticDatabaseCreation`, or `AllowUnvalidatedCertificates` in Production

is rejected at startup (`ValidateOnStart` + `DatabaseConnectionValidator.ValidateOrThrow`) and on every `DbConnection` open attempt (`DatabaseConnectionGuardInterceptor`), before any network packet is sent.

Verified by: `DatabaseConnectionPolicyTests.Configuration_override_via_env_or_cli_to_unauthorized_server_is_rejected`.
