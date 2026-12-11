# P0 Data Classification

Classification levels (institution to confirm names against its information-classification policy):

| Level | Meaning | Handling rules applied in P0 |
|---|---|---|
| **Restricted** | Identity documents, national identifiers, biometric/face images, financial balances, authentication secrets | Access by owner or specific permission only; never in logs (masked); images scanned, validated, re-encoded and stored under server keys; excluded from activity tracking |
| **Confidential** | Personal HR data: name, birth date, address/coordinates, phone, e-mail, marital status, family/martyr records, leave, penalties, salary grade, career movements | Owner or permission; masked in logs; exports require permission |
| **Internal** | Organisation structure, job titles, aggregate statistics, lookups | Authenticated users |
| **Public** | Login page assets | - |

## Inventory

| Data | Store | Level | Encryption in transit | Encryption at rest | Logs / telemetry | Retention |
|---|---|---|---|---|---|---|
| National ID number, card document number, MRZ, SOD hash | SQL `EmployeeNationalCards` | Restricted | TLS to clients; SQL with `TrustServerCertificate=True` (SEC-CFG-03) | Not at application level (SEC-PRIV-05) | Document number masked (last 4) | HR policy (to confirm) |
| National-card front/back/DG2 face images | File storage `documents/national-cards/{employee}/...` | Restricted (biometric) | TLS | Not at application level | Never logged | HR policy |
| Passport number, passport images | SQL `EmployeePassports`, file storage `passports/...` | Restricted | TLS | Not at application level | Never logged | HR policy |
| Residence address and coordinates | SQL `EmployeeResidences` | Confidential | TLS | No | Never logged | HR policy |
| Financial balance and movements | SQL `EmployeeFinancialAccounts`, `EmployeeBalanceTransactions` | Restricted | TLS | No | Amounts not logged | Financial regulation |
| E-mail, phone | SQL `EmployeeEmails`, `EmployeePhones`, Identity | Confidential | TLS | No | Masked (`a***@domain`, last 4 digits) | HR policy |
| Profile photos | File storage | Confidential | TLS | No | No | Until replaced / deleted |
| Passwords | Identity (hashed by ASP.NET Identity) | Restricted | TLS | Hashed | Never | - |
| Refresh tokens | SQL `UserRefreshTokens` (**SHA-256 only**) | Restricted | TLS | Hash only, no clear value | Never (hash only) | Pruned 90 days after use/expiry |
| Passkey credentials | SQL (public keys) | Internal | TLS | Public keys | Never | Until revoked |
| Data Protection keys | `DataProtection-Keys` folder | Restricted | - | DPAPI (Windows) | Never | Key lifetime |
| Activity trail (UI events, search terms) | `App_Data/ActivityLogs/*.jsonl` | Confidential | - | No | Search terms with identifiers masked; typed field values no longer collected | **180 days** (deleted daily) |
| Application logs | `logs/app-log-*.log` | Internal (PII removed) | - | No | CR/LF neutralised, trace ids | 30 days (`FileLoggerOptions.RetainDays`) |
| Dossier verification tokens | URL / QR | Restricted (bearer secret) | TLS | - | Fingerprint only (`sha256:xxxx`) | Token lifetime |
| Telegram bot data (names, birthdays, photos) | Sent to Telegram (external) | Confidential | TLS | External provider | - | **Institutional decision R-06** |

## Secure export

- Dossier PDF of another employee requires `Employees.View` (SEC-AUTHZ-07).
- Excel exports are produced inside authorised pages only; imports are archive-checked (SEC-FILE-03).

## Secure deletion

No production data was deleted in P0. Retention jobs added in P0 delete only operational files/rows that have passed their retention period (activity trail files, consumed/expired refresh-token rows). A retention period for HR records themselves requires an institutional records-management decision (R-07).

## Changes to encryption of stored data

None in P0. Any future field-level encryption must use a staged, reversible migration (dual-read, backfill in batches with verification, then cut-over), approved key management, and must never run directly against production without a tested rollback.
