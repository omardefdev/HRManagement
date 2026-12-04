# PLAN-62 — baseline (P0, 2026-12-04)

Code: `origin/main` = `e75e1ed5` (PLAN-61 merged). Everything below was read before any change of this plan.

## 0.2 — build and tests

| Step | Result |
|---|---|
| `dotnet build HRManagement.slnx -warnaserror` | 0 errors, 0 warnings, 8 min 06 s |
| Unit, filter `PartyAck\|SeparationCompleted\|Keycloak\|Iam005\|Fun005\|Sep060` | 261 passed, 0 failed |
| Integration, same filter (Testcontainers off) | 48 passed, 22 skipped, 0 failed |

## 0.3 — the sync client and the user profile

| Where | `directory-sync` | Its service account's `realm-management` roles | Declared user attributes |
|---|---|---|---|
| Rendered Production | present, service accounts on | none (no service-account entry) | tenant_id, scope_org_unit_id, acceptance_fixture, employee_id |
| Rendered Demo | same | none | same |
| Rendered Acceptance | same | none | same |
| Local template (`realm-hrmanagement-dev.template.json`) | same | none | — |
| Fresh prod-like stack (PLAN-61 images = main) | present; token 200; users query **403** | none (`default-roles-hrmanagement` only) | tenant_id, scope_org_unit_id, acceptance_fixture, employee_id |
| **Demo** (one-off container, read-only) | present; token 200; users query **403** | none (`default-roles-hrmanagement` only) | **none** (username, email, firstName, lastName; `unmanagedAttributePolicy` unset) |

- Demo: `KEYCLOAK_DIRECTORY_SYNC_SECRET` present and non-empty in `/opt/hrm/shared/.env` (counted by name; the value never read into
  the session); the client-credentials token for `directory-sync` with it → 200, so the secret and the client match.
- Demo realm users: 24, all enabled (hradmin and the `e2e-*` users); Keycloak at 1019 MiB of its 1 GiB.
- The prod-like stack's realm: 73 users (the personas); `acc-negative-disabled` and `acc-negative-quarantined` disabled.

**Conclusion:** no realm today lets the sync act (P-7 adds the three roles), and the live demo profile would drop `tenant_id`,
`scope_org_unit_id` and `employee_id` on any admin write (P-7's reconcile adds them).

## 0.4 — the data

| | Prod-like stack | Demo |
|---|---|---|
| Local logins | 73 (the personas) | 500 (`emp000`..`emp499`) |
| without `KeycloakUserId` | 0 | 500 (425 active, 75 inactive; all with an employee) |
| with an employee / without | 64 / 9 | 500 / 0 |
| inactive with an employee | 0 | 75 (OnLeave 25, Seconded 25, Terminated 15, Retired 10) |
| inactive locally, enabled in Keycloak | 0 | 0 (none linked) |
| persona `KeycloakUserId` = its realm user's id | 73 of 73 | — |
| assignments with `ReturnedAt`, not `Returned` | 106 `Active` | 100 `Active`, 19 `Withdrawn` |
| open assignments (`ReturnedAt` empty) | 214 `Active` | 220 `Active` |
| IT tickets of a separation (marker) | 0 | 0 |
| devices assigned / not | 600 / 300 | 200 / 100 |
| active insurance cards of employees in a terminal status | 0 | 0 |
| separation records | Draft 30, Executing 56 | Draft 10, Executing 16, Cancelled 3 |

## The reconciliation's prediction

- Prod-like stack: 0 candidates (no inactive login with an employee; the two negative personas have no employee and are excluded by
  name too).
- **Demo:** 75 candidates (inactive with an employee, all `emp###`), none linked, no Keycloak user of their username → **nothing
  disabled**; they are listed («لا مستخدم مرتبط في Keycloak»). No administrator, `hradmin` or `e2e-*` among them.

## The paths (P-13)

The inventory of every test, helper and server check that executes a separation or hires through the hire saga, and every assertion
on a party's evidence, the parties' list or the items' count: `artifacts/plan62/p0-paths-inventory.md` (not committed). Its findings
that change older tests: `Sep060DecisionAndChecklistTests` (10 steps), `Fun002SeparationJourneyTests` (the matrix),
`Sep060RollbackReadingTests` (10 items after the reconciler), `PeripheralConsumerIntegrationTests` (version 1; Admin.Logistics returns),
`Wf045AssetApprovalLoopTests` (the Admin.Logistics party returns), `SeparationCompletedConsumerTests` (the Auth safety net),
`AcSep60VpsChecks` (every open demo record has 10 items), `AcIam52VpsChecks` (the demo's sync off). No test or script reads the old
evidence strings.

## Red on `main`, not this plan's (recorded before)

`scripts/pol049-validate.ps1` and `scripts/acceptance-baseline-validate.ps1` (state recorded in P5 and after).
