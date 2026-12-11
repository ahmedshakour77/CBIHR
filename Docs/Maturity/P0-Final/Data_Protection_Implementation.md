# Data Protection Implementation (FC-03)

Date: 2026-12-11. Classification follows `Docs/Maturity/P0/P0_Data_Classification.md`
(Public / Internal / Confidential / Restricted).

## In transit

- HTTPS everywhere (`UseHsts`, `UseHttpsRedirection`); HSTS in non-Development.
- **SQL Server**: Production connections must be encrypted with certificate
  validation (FC-04, enforced fail-closed in the connection validator).
- No sensitive data in URLs/query strings for app flows; CSP `form-action`
  restricts form posts; `Referrer-Policy: strict-origin-when-cross-origin`.

## At rest — evaluation and decision (SEC-PRIV-05)

| Option | Assessment | Decision |
|---|---|---|
| **SQL Server TDE** | Transparent to the app; encrypts data + backups at rest with zero impact on search/filter/sort/indexing/reports; built-in key management via EKM/AKV possible. | **Recommended primary mechanism.** Requires SQL Server edition/feature provisioning → institutional/infrastructure approval. |
| **Always Encrypted** | Strongest for individual columns (national ID), but breaks search/filtering/joins on encrypted columns, requires certificate provisioning on clients, and would need query redesign. | Not selected for P0; candidate for a later phase targeting a single column if the institution requires it. |
| **Application-level encryption** | Full control but home-grown key management, irreversible impact on reporting/imports, high migration cost. | Not selected — rejected as a custom crypto layer. |
| **ASP.NET Core Data Protection API** | Correctly used today for **ephemeral/token-class** secrets only (Canva OAuth tokens, magic-login tokens, Telegram bot token, DataProtection key XML via DPAPI). | Keep for its purpose; explicitly **not** a database-encryption substitute. |

Planned migration (reversible, staged — **not executed in this task**):
1. Approve + enable TDE on the HR database (enterprise feature / OK for Standard
   via the checklist in `Production_Deployment_Checklist.md`).
2. Verify backup/restore + performance baselines on the staging copy.
3. Rollback = restore pre-migration backup; TDE removal is offline and safe.
No column-level changes, no data modification, no downtime class beyond a
maintenance window.

## Field-level controls implemented now

- **Response masking** (`Services/Security/SensitiveDataMasking`): national ID /
  IBAN reveal last 4, phone last 3, MRZ fully redacted. Applied: civil-data
  cross-record reads return a **masked national ID** unless the caller holds
  `NationalCards.View`; the caller's own record is never masked (mobile
  self-service contract unchanged). Verified by 6 unit tests + 3 integration
  tests (FormationManager masked, Supervisor full, own full).
- **Sensitive-read auditing**: `NATIONAL_CARD_VIEW` and `PASSPORT_VIEW` events go
  to the `AuditLog` table + Security activity trail (via AuditLogger); failures
  to audit are logged loudly and never block the read silently.
- **Logging redaction** (P0, extended): LogSanitizer masks identifiers, IBANs,
  emails in all log sinks; CSP report endpoint sanitizes the same way.
- **Dossier exports**: already audited with a verification token + data digest
  (P0) — retained.

## Key management

- DataProtection keys: `{ContentRoot}/App_Data/DataProtection-Keys`, DPAPI
  machine-encrypted at rest (Windows); purpose-isolated protectors per feature.
  **SEC-CFG-05 residual**: on a future Linux host, DPAPI is unavailable — keys
  must be protected with an X.509 certificate or a network key store; deployment
  checklist item.
- No encryption key is stored next to its data or in code. Bearer/refresh token
  secrets are SHA-256 hashes or short-lived DataProtection payloads.

## Impact review (search / filter / sort / index / reports / import / API / backup)

The only response contract change is the masked national ID on **cross-record**
civil-data reads for roles without `NationalCards.View` (verified: no Blazor page
consumes that endpoint; mobile self-service reads `/me`, unchanged). TDE has no
query-semantics impact. No indexes, imports, reports, or backup procedures are
affected by this task.
