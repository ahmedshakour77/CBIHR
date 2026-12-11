# External Service Security Policy (FC-05)

Date: 2026-12-11 · Enforced in code (`Options/ExternalServiceSecurityOptions.cs`,
section `ExternalServices`) and covered by `ExternalServicePolicyTests` (4 tests).

## Approved services

| Service | Status | Data shared | Controls |
|---|---|---|---|
| Microsoft sign-in (Entra OAuth) | **Approved, required** | identity tokens only | PKCE/correlation cookies, configured redirect URIs; never disabled by policy |
| On-prem Active Directory (LDAP/S) | **Approved, required** | credentials for auth only | domain-scoped, rate-limited login throttle |
| Microsoft Graph | Approved | read-only `/me` profile fields | user's own token; named HTTP client now has explicit base address + policy timeout (was unconfigured); JWT shape-validated before use |
| Canva | Optional | aggregate HR statistics only — counts/averages, **no personal data** | OAuth2 + PKCE, tokens DataProtection-encrypted at rest |
| Telegram birthday bot | **Disabled by default** | employee names, birth dates, photos | see below |
| Google Fonts / map tiles | Approved static | none (fonts, map tiles) | CSP allowlist only |
| AmlConnectivity probe | Local | none — DNS/TCP/ICMP probes to `aml.lan` | no data leaves the machine |

## Policy rules

1. **Opt-in by default**: `ExternalServices:TelegramEnabled` defaults to **false**.
   The bot's own stored `IsEnabled` is ANDed with the institutional switch —
   even a configured bot cannot poll or send until the institution flips the
   master switch. Broadcasting/individual sends return a clear policy message
   while disabled. Verified by tests.
2. **Domain allowlist** (`ApprovedDomains`): documents the hosts the application
   may call; SSRF guards in code (Google-host restriction in the residence
   short-link resolver, absolute-URL pinning) remain the second line.
3. **Timeouts**: outbound calls use the policy timeout (default 30 s, clamped
   5–120 s) — applied to the Telegram client and the MicrosoftGraph client.
4. **Token storage**: the Telegram bot token is written to disk ONLY as a
   DataProtection-encrypted blob (`BotTokenProtected`); the plaintext field is
   never persisted; legacy plaintext files are migrated on save. Verified:
   encrypted round-trip + the blob never leaves the server via `GetConfig()`.
5. **No personal data exfiltration**: no employee personal/financial data is
   sent to any external service except the Telegram bot (disabled by default)
   and Canva (aggregate-only payloads, verified in `CanvaService`).
6. **Leak prevention**: URLs, query strings, headers, logs and analytics are
   covered by LogSanitizer + CSP `form-action`/`connect-src` restrictions; the
   CSP violation endpoint itself sanitizes received URIs before logging.

## Connection auditing

Outbound integration errors are logged per service (Telegram `LastError` +
structured logs, Canva OAuth errors, Microsoft OAuth failures with the redirect
context). Full request/response auditing of external calls is not enabled to
avoid capturing personal data in logs — errors only, sanitized.

## Operational notes

- Enabling Telegram requires: set `ExternalServices:TelegramEnabled=true`, enter
  the bot token in the admin UI, authorize chats (PIN ≥ 12 chars or admin
  approval queue, rate-limited). Each step is explicit and auditable.
- Disabling is safe at any time: flip the switch — polling stops, sends return
  the policy message, no data corruption.
