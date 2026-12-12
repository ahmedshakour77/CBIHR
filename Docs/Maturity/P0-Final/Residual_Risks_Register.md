# Residual Risks Register

Date: 2026-12-13.

| ID | Risk | Severity | Owner | Status | Notes |
|---|---|---|---|---|---|
| R-P0-01 | Six open High-severity CodeQL alerts (#23, #24, #25, #28, #29, #30) on `main` | **High** | Engineering / AppSec | **Open (Blocked)** | Exact rule/file/line requires GitHub Security tab / SARIF inspection after CI run on `main`. |
| R-FC-01 | Production SQL Server TLS certificate (`Encrypt=True;TrustServerCertificate=False`) | **High (Blocking Go-Live)** | Infrastructure | **Pending Deployment Prerequisite** | App enforces strict validation and refuses to connect without a trusted certificate. |
| R-FC-02 | Transparent Data Encryption (TDE) at rest | **Medium** | Institution / DBA | **Pending Deployment Prerequisite** | Planned in `Production_Deployment_Checklist.md`; requires production SQL Server access. |
| R-FC-03 | Organizational-unit scoping (`EnableOrganizationalUnitScoping=false`) | **Medium** | Institution | **Requires Institutional Approval** | Service and tests implemented; exact unit-visibility rule awaits business sign-off. |
| R-FC-04 | Audit trail tamper-evidence vs WORM storage | **Low** | Operations | **Open** | Hash chain detects tampering; OS ACLs / WORM backup needed for tamper-proofing. |
| R-FC-05 | Session revocation cache window (15s on non-sensitive reads) | **Low** | Security | **Accepted / Configurable** | `RequireFreshSession` bypasses cache on sensitive operations. |
| R-FC-06 | QuestPDF (`LIC-03`) & ApexCharts (`LIC-04`) commercial licensing | **Medium** | Institution / Legal | **Excluded from P0 Closure Scope** | Explicitly excluded per project owner directive; no maturity points awarded. |
