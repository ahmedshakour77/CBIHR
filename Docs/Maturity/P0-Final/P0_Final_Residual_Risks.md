# P0-Final — Residual Risks

Date: 2026-12-11. Everything below is documented honestly; none is hidden by a
gate or an exclusion.

## R-FC-01 — SQL Server certificate (blocking for production connection)

The validator now **enforces** encrypted, certificate-validated connections in
Production (fail-closed). But the infrastructure must actually provide the
certificate: until it is installed and trusted, the production app will refuse
to connect — by design, but it is a deployment prerequisite, not a completed
item. Owner: infrastructure. See checklist §1.

## R-FC-02 — Encryption at rest (SEC-PRIV-05, still institutional)

TDE is decided and planned, not enabled — enabling it requires server access the
task explicitly withheld. Until then, Restricted-class data at rest relies on
Windows volume/ACL protection of the database files. Owner: institution.

## R-FC-03 — Organizational-unit scoping (SEC-AUTHZ-15, still institutional)

The centralized scope service + closure-table resolver are implemented and
tested, but `EnableOrganizationalUnitScoping` ships **false**: the exact rule
("which units may a manager see?") is an institutional decision. Until then,
permission-holding staff can read records institution-wide, matching the
pre-existing approved behaviour. Enabling without approval would invent a
business rule — deliberately not done.

## R-FC-04 — Audit chain is tamper-evident, not tamper-proof

Hash chaining detects any modification/deletion/insertion, and the queue can no
longer drop events silently — but prevention still depends on filesystem ACLs
on `App_Data/ActivityLogs` and on admins not having both app and OS access.
Snapshot/backing the folder to WORM storage would close the gap further.
Owner: operations.

## R-FC-05 — Session check cache window

Revocation evicts the cache immediately (tested), and sensitive operations
bypass the cache entirely (`RequireFreshSession`). A non-sensitive request can
still rely on a cached "active" answer for up to `SessionCheckCacheDuration`
(15 s default) in the window between an account lockout (via repeated failed
passwords — a path that does not revoke refresh tokens) and cache expiry. Risk
is limited to read-only endpoints for ≤ 15 s. Mitigation if the institution
wants zero: lower `Authentication:Sessions:SessionCheckCacheDuration`.

## R-FC-06 — Cookie-identity stamp interval

Cookie sessions re-validate the security stamp on Identity's
`SecurityStampValidationInterval` (1 minute). Force-logout revokes instantly for
token-API sessions (hr_sid) and within that interval for cookies. Inherent to
the current single-instance, no-Redis design (adding an external store was
prohibited).

## R-FC-07 — CSP remaining exceptions

`script-src 'unsafe-inline'` stays solely because of the **framework-generated
`<ImportMap>`** block (no nonce support); `style-src 'unsafe-inline'` stays for
the design system's `style=""` attributes. All hand-written inline scripts were
eliminated. `wasm-unsafe-eval` stays for the tesseract OCR engine (verified in
use for passport MRZ reading).

## R-FC-08 — /Account/Login 500 in the Testing host (pre-existing)

Verified identical at pre-P0-Final HEAD via worktree comparison; the Testing
host's prerendering of the Identity login page fails for reasons predating this
work (API auth flows unaffected). Filed for a separate, non-security fix so as
not to mix an unrelated functional change into a security closure.

## R-FC-09 — EF tooling snapshot behaviour

EF Core 11's synchronous `Migrate()` reports a false-positive pending-model
drift against the pre-EF11 snapshot (async path and design-time gate agree the
model is clean; tools pinned to 11.0.1). Cosmetic; a future housekeeping change
can re-scaffold the snapshot. Application behaviour is unaffected.

## R-FC-10 — Not carried forward (unchanged from P0)

DataProtection key protection on a future Linux host (SEC-CFG-05), dev-only raw
DDL fallbacks (SEC-DB-04), xunit 2.9.3 deprecation (SEC-DEP-04), antiforgery
posture on bearer endpoints (by design, R-05), and the two **project-owner-
excluded** licence items (QuestPDF LIC-03, ApexCharts LIC-04 — exclusion is a
scoping decision, not legal advice or compliance evidence).
