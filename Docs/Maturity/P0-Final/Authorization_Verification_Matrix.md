# Authorization Verification Matrix (FC-02)

Date: 2026-12-11. Verification moved beyond attribute/metadata checks to
**real authenticated users** through the full pipeline: the test-only
`TestBearer` scheme (Testing environment + `Testing:EnableTestAuth` only; the
handler re-verifies both gates) authenticates a seeded username, and the
database claims synchronizer loads the genuine stored roles/permissions/employee
link. Denials are asserted by HTTP status.

## Centralized authority

`AdministrativeScopeAuthorizationService` (Security/) is the single rule owner:
own record OR feature permission (deny by default, least privilege, explicit
other-employee requests refused — never redirected). `RecordAccess` is now a
façade over it; the civil-data endpoint's local **role list** was replaced by the
permission authority (`Employees.View` — identical population, no role passes by
name alone). Optional organizational-unit scoping
(`Authorization:Scope:EnableOrganizationalUnitScoping`) is implemented with a
closure-table resolver but ships **disabled** — enabling it is institutional
decision SEC-AUTHZ-15; until then the approved rule is preserved and ambiguous
access denies.

## Role × capability matrix (verified)

| Capability | Admin | HRManager | Supervisor | FormationManager | Employee | Integration acct |
|---|---|---|---|---|---|---|
| Own employee record (GET /api/employees/{self}) | ✔ | ✔ | ✔ | ✔ | ✔ | n/a (unlinked) |
| Other employee record (permission-based) | ✔ | ✔ | ✔ | ✔ | ✘ (404, no existence leak) | ✘ |
| Own civil data (full national ID) | ✔ | ✔ | ✔ | ✔ | ✔ | ✘ |
| Other's civil data | ✔ full | ✔ full | ✔ full (holds NationalCards.View) | ✔ **masked national ID** | ✘ 403 | ✘ |
| Civil-data import (AdminOnly) | ✔ | ✘ 403 | ✘ 403 | ✘ 403 | ✘ 403 | ✘ |
| Anonymous | — everything 401 | | | | | |

Horizontal escalation (employee→other): **blocked (404)**. Vertical escalation
(employee→admin endpoint): **blocked (403)**. Permission-less authenticated
account: **denied by default (404)**. Integration/technical accounts hold no
implicit record access (own-record semantics require an employee link they never
have).

## Unit verification — `AdministrativeScopeServiceTests` (13 tests)

Anonymous denial; every role reads its own record; horizontal/vertical
escalation denial; integration-account isolation; Edit→View implication; default
target resolution; never-redirect guarantee; scoped access (enabled): inside /
outside subtree / unknown-unit fail-closed; exempt roles (Admin, HRManager,
AllFormations.View) bypass the resolver; scoping disabled ⇒ permission alone
suffices (current approved behaviour).

## Integration verification — `AuthenticatedAuthorizationTests` (13 tests, LocalDB)

Own-record 200; cross-record 404; supervisor cross-record 200; unauthenticated
401; no-permission account denied; vertical escalation 403; supervisor civil
data 200; employee civil data of another 403; admin civil data 200;
FormationManager cross-read masked; supervisor (NationalCards.View) full;
own-record never masked.

## Scope note

Employee list visibility across formations/units remains permission-wide by
design (SEC-AUTHZ-15 pending); the centralized service + configurable scope are
the delivery vehicle once the institution approves the rule. No new access rule
was invented; where the task left a rule open, access stayed unchanged and the
decision was logged for approval.
