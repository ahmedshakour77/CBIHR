# P0 Authorization Matrix

## 1. Principles (enforced after P0)

1. **Deny by default.** Every Minimal API group is mounted under `app.MapGroup(string.Empty).RequireAuthorization(ApiBearer)` (`Program.cs`, marker SEC-AUTHZ-14). An endpoint is public only with an explicit `.AllowAnonymous()` and an entry in the table in section 2. The integration test `SEC_AUTHZ_02_EveryApiEndpoint_RequiresAuthorization_OrIsAnExplicitlyListedPublicEndpoint` enumerates **every** `/api/` endpoint of the running application and fails on any other anonymous endpoint.
2. **Function level (BFLA).** Privileged functions require their feature permission policy (`Permissions.*`, resolved by `PermissionResolver`; `Admin` holds all).
3. **Object level (BOLA / IDOR).** Employee-owned records use `RecordAccess`: a caller may act on a record when it is **their own** or when they hold **the specific feature permission** for that record type. A request naming another employee without that permission is refused (403), never silently redirected. `StaffRoles.IsStaff` is a navigation signal only.
4. **Session validity on every request.** Bearer tokens carry `hr_sid`; `DatabaseClaimsTransformation` rejects revoked sessions, deleted/locked users and failed synchronisation (fail closed).
5. **Mass assignment.** Server-owned fields (leave status, computed days, workflow actor) are never taken from the client for callers without the edit permission.

## 2. Documented anonymous endpoints

| Endpoint | Why anonymous | Compensating controls |
|---|---|---|
| `/api/auth/*` (login, AD login, refresh, logout, Microsoft/passkey ceremonies) | They establish or end a session | Rate limiter `auth-limit`, lockout, refresh-token rotation and replay detection, logout always 204 |
| `/api/network/aml-connectivity` | Pre-login probe deciding whether domain sign-in is offered | Returns one boolean only |
| `/api/canva/callback` | OAuth redirect target | One-time cached `state`; redirects only to the stored return URL |

## 3. Matrix by API group

Legend: **Bearer** = authenticated session required (default). Own = caller's own record. Perm = the named feature permission.

| Group (route) | Function-level policy | Object-level rule | Notes / finding |
|---|---|---|---|
| Auth `/api/auth` | Anonymous ceremonies; `logout-all` Bearer | Session = caller's own | SEC-AUTHN-01..06 |
| Passkeys `/api/auth/passkey` | Bearer for registration/management; assertion anonymous | Own credentials | existing hardening tests |
| Employees `/api/employees` | Bearer; `Employees.Edit` for writes; AdminOnly for admin operations | Own or `Employees.View` | |
| Employee statistics `/api/employees/statistics` | Bearer | Aggregates only | R-03 (aggregate data visible to every employee) |
| Dossier PDF `/api/employees/{id}/dossier-pdf`, `/api/employees/me/dossier-pdf` | Bearer | Own or `Employees.View` | SEC-AUTHZ-07 |
| Profile photo `/api/employees/{id}/profile-photo` | Bearer | Read: own / reader roles; write/delete: own or photo edit permission | SEC-AUTHZ-09 |
| Civil data `/api/employees/civil-data` | Bearer; AdminOnly for import | Own or permission | |
| Documents `/api/documents` | Bearer; `Staff` for listing | Write passport / residence / national-card images: own or `Passports.Edit` / `Residences.Edit` / `NationalCards.Edit` | SEC-AUTHZ-02 |
| Passport `/api/passport` | Bearer | Own or `Passports.Edit` | SEC-FILE-02 |
| Residence `/api/residence` | Bearer; `Staff` for lists | Read other employee: `Residences.View` | SEC-AUTHZ-03 |
| National cards `/api/national-cards` | Bearer | Register for another employee: `NationalCards.Edit`; image read: own or permission | SEC-AUTHZ-04/05 |
| Leaves `/api/leaves` | Bearer; `Leaves.View` lists; `Leaves.Edit` administrative actions | Without `Leaves.Edit`: own leave only, status forced to under review, days computed, overlap 409 | SEC-BIZ-01/02 |
| Courses `/api/courses` | Bearer; **POST requires `Courses.Edit`**; AdminOnly for admin operations | Own records for self-service | SEC-AUTHZ-08 (integration-tested) |
| Career movements `/api/movements` | Bearer; AdminOnly for writes | - | |
| Excel imports `/api/import` | Per-import policies (`Import*`, AdminOnly) | - | SEC-FILE-03 (archive guard) |
| Appreciation letters import | AdminOnly / import policy | - | |
| Employee import | `ImportEmployees` | - | |
| Salary scale `/api/salary-scale` | `Salaries.View`; AdminOnly for writes | - | |
| Workflows `/api` (workflow routes) | Bearer; start: `Workflows.Edit`; definitions create/version/publish: `ManageWorkflows` | Task actions and reassignment: only tasks the caller may view (`IWorkflowAuthorizationService`); allowed states only | SEC-AUTHZ-10/11/12, SEC-BIZ-04/05 |
| Notifications `/api/notifications` | Bearer | Own notifications | |
| Feedback `/api/feedback` | Bearer | Own submissions; management by permission | existing security tests |
| Work continuation `/api/requests` | Bearer | Own requests | |
| Activity `/api/activity` | Bearer | Records for the caller only; UI categories only | SEC-LOG-03 |
| Canva `/api/canva` | `ManageCanva` (callback anonymous, see section 2) | - | |
| AML probe `/api/network/aml-connectivity` | Anonymous (section 2) | - | |

## 4. Blazor UI

Pages use `[Authorize]` / permission attributes and the same `PermissionResolver`. The employee file (`EmployeeProfile.razor`) opens another employee's record only with `Employees.View/Edit` (SEC-AUTHZ-06). UI checks are verified by code review in P0; component tests (bUnit) are planned for P1.

## 5. Open items

| Item | Status |
|---|---|
| Org-unit (formation) scope as a general record-level rule | Requires Institutional Approval (SEC-AUTHZ-15) |
| Authenticated per-role HTTP tests for every group | P1 (deny-by-default and function-level samples are tested now) |
