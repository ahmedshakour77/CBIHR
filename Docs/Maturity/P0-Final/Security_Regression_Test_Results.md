# Security Regression Test Results

Date: 2026-12-13.

## 1. Local Execution Summary (Post-Final Edit)

| Check | Command | Result |
|---|---|---|
| Release Build | `dotnet build API.HR.Node.slnx --configuration Release` | **Passed** (0 Errors, 3 Warnings in test project) |
| Full Test Suite (Unit + Integration + Security Regression) | `dotnet test API.HR.Node.Tests/API.HR.Node.Tests.csproj --no-build --configuration Release --verbosity minimal` | **Passed: 470 / 470** (Failed: 0, Skipped: 0, Duration: 12 s) |
| CI Unit & Security Filter | `dotnet test API.HR.Node.Tests/API.HR.Node.Tests.csproj --no-build --configuration Release --filter "Category!=Integration&FullyQualifiedName!~Defender_FindEngine_DiscoversEngineOnWindows" --verbosity minimal` | **Passed: 443 / 443** (Failed: 0, Skipped: 0, Duration: 2 s) |
| CI Integration & Windows Security Filter | `dotnet test API.HR.Node.Tests/API.HR.Node.Tests.csproj --no-build --configuration Release --filter "Category=Integration\|FullyQualifiedName~LocalDbOnlyConnectionGuardTests\|FullyQualifiedName~Defender_FindEngine_DiscoversEngineOnWindows" --verbosity minimal` | **Passed: 31 / 31** (Failed: 0, Skipped: 0, Duration: 11 s) |
| EF Core Migration Validation & Script | `dotnet ef migrations has-pending-model-changes` & `dotnet ef migrations script --idempotent` (isolated LocalDB env) | **Passed** (`No changes have been made to the model since the last migration.`) |
| NuGet Vulnerability Scan (direct + transitive) | `dotnet list API.HR.Node.slnx package --vulnerable --include-transitive --format json` + `python eng/check-vulnerabilities.py` | **Passed** (`Blocking vulnerabilities: 0`) |

## 2. Database Isolation Test Coverage (`DatabaseConnectionPolicyTests`)

All 24 tests in `DatabaseConnectionPolicyTests` pass using synthetic connection strings and pre-network `DbConnectionInterceptor` checks (`ConnectionState.Closed`):
- Unauthorized server and instance rejection (`External_sql_server_is_rejected`, `Unauthorized_sql_instance_is_rejected`)
- Unauthorized database rejection (`Wrong_database_name_is_rejected`)
- Empty allowlist and disabled allowlist rejection across `Production`, `Development`, `Testing`, `Staging` (`Enforced_allowlist_with_empty_entries_fails_closed`, `Disabled_allowlist_is_rejected_in_every_environment`)
- Production bypass attempts rejected (`Production_rejects_unencrypted_connections`, `Production_rejects_trust_server_certificate`, `Production_rejects_unvalidated_certificate_override_flag`, `Production_rejects_automatic_migration_and_creation_flags`)
- Configuration override attempts via env/CLI rejected (`Configuration_override_via_env_or_cli_to_unauthorized_server_is_rejected`)
- Prohibited flags (`External_servers_and_test_to_production_flags_are_permanently_prohibited`)
- Redirection & credential injection (`Connection_string_override_via_attachdbfilename_is_rejected`, `Unapproved_failover_partner_is_rejected`, `UserInstance_and_network_redirection_keywords_are_rejected`, `Inline_sql_credentials_are_rejected`)
- Synchronous and asynchronous interceptor blocking (`Guard_interceptor_blocks_disallowed_connection_synchronously`, `Guard_interceptor_blocks_disallowed_connection_asynchronously`)
- Test-to-production isolation and maintenance guards (`Production_database_access_from_testing_is_rejected`, `Schema_changing_operations_are_blocked_in_production_and_testing`)

## 3. Integration Test Concurrency Fix

`EndpointAuthorizationMatrixTests`, `CspReportingIntegrationTests`, `TransactionConcurrencyIntegrationTests`, and `AuthenticatedAuthorizationTests` were consolidated into a single `[Collection("IsolatedAppCollection")]` (`ICollectionFixture<IsolatedAppFactory>`) to eliminate the parallel LocalDB creation/seeding race on `API_HR_Node_P0_EndpointTests`.
