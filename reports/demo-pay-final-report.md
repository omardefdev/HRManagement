# DEMO-PAY — final report: the demo server ready to show a full payroll cycle

Side task outside the plan sequence. Prompt: `docs/acceptance-plans/execution/DEMO-PAY-AGENT-PROMPT.md`. Progress and every server change
with its undo: `reports/demo-pay-progress.md`. PR: https://github.com/omardefdev/HRManagement/pull/63. No runtime code changed and nothing
was deployed: the demo keeps `b48068776b84`.

## 1. What the demo now holds (all through the product, no SQL write)

| | Before | After |
|---|---|---|
| Realm users | 20 | 24: `e2e-payroll-approver-2`, `e2e-payroll-poster`, `e2e-auditor`, `e2e-auditor-2` added |
| Employment records with a regime | 0 of 500 | 500 of 500 (`law50`, 500 «unclassified» exceptions resolved on HR.Core's screen) |
| Payable employees with an account in force | 0 of 425 | 424 of 425 (test IBANs `DPAY…`); X has one waiting |
| Closed attendance months | 2026-08 for one unit (the checks') | + 2026-10 (477 employees) and 2026-11 (475), whole agency |
| Payroll runs of the demo's months | 2026-01..06 (seeded) | + 2026-10 (M1) `Posted`, its batch `Settled`; 2026-11 (M2) none |

- **M1 = 2026-10**, rehearsed from the calculation to `Settled` (a finished example to browse). **M2 = 2026-11**, attendance closed with its
  475 receipts and no run: a presenter creates it in front of customers.
- **X** = `002261f6-…` (the payable employee with the lowest id): held `NO-ACCOUNT` in M1 and released; after M1 his account was retired and a
  new one registered, waiting, for M2's demo. **Y** = `01b28b6e-…`: two seeded absent days in October, two entered in November.
- The months: M1 and M2 are the two latest ended months with no live run and none the checks keep. 2026-09/2026-10 was the other pair, but
  closing both would leave AC-LVA-57's screens check no open record outside August; September stays open.

## 2. The rehearsal of M1, step by step

| # | Person | Act | Answer |
|---|---|---|---|
| 0 | e2e-payroll-processor | `POST runs` (2026-10) | 201, run `b5903bdb-…` |
| 1 | processor | `GET frameworks?code=LAW_50_2004` | v1 `Published`, in force since 2000-01-01 |
| 2 | (C_accounts) processor / approver | 424 registered and verified; X registered | X alone without an account in force |
| 3 | — | left out: D-53-1 refuses a past month | — |
| 4 | (D_attendance_m1) e2e-delegate-hr | bulk entry from the root unit, `periods/2026-10/close` | 477 closed; 477 receipts; Y 2 absent days |
| 5 | processor | `calculate` (job 8 s), `validate` (2 s); reads | nobody missing; Y's «خصم غياب — فترة الحضور 2026-10» = base × 2 / 20 (payroll's calendar: 20 working days); provenance LAW_50_2004; bank readiness: X alone; net 138,583,390.00 |
| 6 | processor / e2e-payroll-approver | `submit-for-review`; `reject` with a note | `Draft`, revision 2 |
| 7 | processor / approver | adjustments screens: +25,000 for Y entered, approved; calculate, validate, submit | Y: net = gross − deductions + adjustments; net 138,608,390.00 |
| 8 | approver / e2e-payroll-approver-2 | `approve` ×2 | «1 of 2», then `Approved` (above 50,000,000) |
| 9 | e2e-auditor / e2e-auditor-2 | «مراجعة الرواتب» screens: open, close | «تم فتح سجل المراجعة؛ يغلقه مدقق آخر», «تم إغلاق سجل المراجعة.» |
| 10 | e2e-payroll-poster | `post` | `Posted`; batch `Pending`, 425 orders: 424 `Draft`, X `Held` `NO-ACCOUNT` |
| 11 | poster | `process` | one `Initial` file: 424 orders, 138,394,185.00 (= its orders); X not in it; no other hold |
| 12 | approver | X's account `verify` | X's order pinned, `NO-ACCOUNT` lifted |
| 13 | poster | `submit-held` | a `HeldRelease` file: X's order, 214,205.00 |
| 14 | processor | 425 payslips | each net = its order; Σ orders = 138,608,390.00 = the run's net |
| 15 | poster / approver | `ack` (`DEMO-ACK-2026-10`), settlement request (`DEMO-STMT-2026-10`, 138,608,390.00), decision | the poster's own decision 403; batch `Settled`, 425 orders `Settled` |

Three attempts reached this, none cancelling anything: (1) the tool's own check of Y's deduction assumed the attendance week's 21 working days,
while payroll's calendar has 20 in October 2026 (an official holiday) — PLAN-59's tolerance was restored; (2) a calculation is frozen once
validated, so the tool now keeps a frozen calculation and goes on; the review through the API answered 400 (§6); (3) the review on its
screens, then steps 10–15.

## 3. The checks adapted, and the meaning each keeps

| Check | Its premise was | Now |
|---|---|---|
| AC-PAY-55 migration | no account in force or waiting; none outside `CHK55`; no line or snapshot pins one | no account without a registrar (nothing moved); every account is the checks' (`CHK55`) or the preparation's (`DPAY`), none of the checks left in force or waiting; no line or snapshot pins any other |
| AC-PAY-55 account | an employee with no account | acts on an employee whose account in force is the preparation's; its verification retires that account, so the check gives it back (same number, the demo's reference); nothing of the demo's money, holds or profiles moved |
| AC-PAY-55 second account, screens | an employee with no account; nothing in force or waiting on the demo | a check's account is a second one beside the account in force (one in force, one waiting is the product's rule); nothing of the checks left; the preparation's accounts in force as they were |
| AC-PAY-55 readiness | the newest run with lines has no pinned account | the newest run calculated before any account existed |
| AC-PAY-56 migration | every run before 2028-09 is the seed's: revision 1, no poster, not cancelled | asserted on the seeded runs (no creator); the runs a person made in the demo's months must be regular runs of `e2e-payroll-processor`, none cancelled with the checks' reason |
| AC-LVA-57 migration | outside August every record is manual or leave-made | a record the migration saw is manual or leave-made; bulk-entry records a person wrote after PLAN-57's deploy (2026-11-26 04:53:01Z) are counted on their own |
| AC-LVA-57 gate | the newest live demo run has everyone missing | the newest live demo run whose month nobody closed |

Not changed (they read the new state and still pass by the code): AC-PAY-54 (the last posted month is M1), AC-PAY-58's and AC-PAY-59's
newest batch and posted run (M1's), AC-IAM-52. The whole-table pictures (`PAY058_VPS_*`, `PAY059_VPS_*`, `SEP060`'s, `LVA057_VPS_*`,
`PAY056_VPS_*`) are «as before this deploy» values, taken just before each deploy (PLAN-60's rule); they need no change.

## 4. The older server checks on the demo (D3.5)

One file at a time by their tests' names, each under `--blame-hang-timeout 20m`, after the preparation and the rehearsal (00:12:34–02:45:58Z,
2 h 33 min), then the smoke:

| File | Result |
|---|---|
| `AcPay54VpsChecks.cs` | 4/4 |
| `AcPay55VpsChecks.cs` (adapted) | 5/5 |
| `AcPay56VpsChecks.cs` (migration adapted) | 5/5 |
| `AcPay58VpsChecks.cs` | 5/5 |
| `AcPay59VpsChecks.cs` | 2/4 in the sweep; the other two need the pre-deploy picture and tag variables a plan sets — with the picture taken at 02:47Z by their own expressions and `PAY059_VPS_TAG=b48068776b84`, both pass alone |
| `AcLva57VpsChecks.cs` (migration and gate adapted) | 5/5 (the screens check found September's open records) |
| `AcIam50VpsChecks.cs` .. `AcIam52VpsChecks.cs` | 4/4 each |
| `AcIam53VpsChecks.cs` | 3/4: the screens check failed three times alone in Chromium on this machine (`chromewebdata/` at sign-in, `net::ERR_NETWORK_CHANGED` ×5, a 60 s navigation timeout) while payroll-web answered those pages in about 20 ms — this machine's known flicker (the owner's restarting `hrm-keycloak` dev container), not the demo's state |
| `AcOps39VpsChecks.cs` | 2/2 |
| `scripts/vps/smoke.ps1 -RequireIntegrationWiring` | 50 pass, 0 fail, 1 warn (the client-side port probe, as always) |

Every adapted check passed on the demo that now moves money. After them the demo is as the preparation left it (`Z_status`, 03:05Z): no
unclassified regime, 424 accounts in force and X's waiting, M1 posted and settled, M2 closed with 475 receipts and no run. The account check
acted on the second-lowest employee, retired his `DPAY` account by its own verification and gave it back (same number, the demo's reference).

## 5. What the next plans' server phases must know

- **The demo moves money now.** M1 (2026-10) is posted and settled; its batch is the newest, with 425 orders and two files; accounts in force
  exist for 424 employees. Take the picture variables just before a deploy, as PLAN-60 did.
- **The months:** 2026-08 (AC-LVA-57), 2028-09 and later (AC-PAY-56), the next month (AC-IAM-53) as before; 2026-10 and 2026-11 are the
  demo's; 2026-09 stays open for AC-LVA-57's screens check; 2026-07 is free.
- **The users:** `e2e-payroll-approver-2`, `e2e-payroll-poster`, `e2e-auditor`, `e2e-auditor-2` exist; a check that needs a poster, a second
  approver or a reviewer can use them.
- **Keycloak's memory:** running `kcadm` inside the Keycloak container (1 GiB, about 850 MiB in use) restarted it once; add users from a
  sibling container (the header of `scripts/vps/add-demo-user.sh`).
- **The review API through `/api/payroll`** answered a demo cookie session 400 (antiforgery); the review screens work. To look at in a plan.
- **STR-002:** after 2027-01-31 the demo cannot calculate until the owner renews the interim exceptions.

## 6. Found on the way

- `POST /api/payroll/runs/{id}/audit-records` with the token of `/api/payroll/audit-records/antiforgery`, as `e2e-auditor` through the gateway
  with a cookie session: 400 (the empty ProblemDetails of an `[ApiController]`'s antiforgery refusal). The acceptance stacks drive it with
  bearer clients. The screens are what a presenter uses; a plan may look at the reviewer's API path for browser sessions.
- M1's calculation took the 95 approved `System` adjustments the AC-OPS-38 checks had left free: the product's rule (a regular run takes
  every approved free adjustment).
- The bulk entry also writes days for the employees in service without a pay profile (52 in October): HR.Core's eligibility is not payroll's.

## 7. The backup and the undo

`/opt/hrm/backups/pre-demo-pay-20261202T220053Z` (700/600): `pg_dumpall.sql` 71,457,226 bytes, 17 `CREATE DATABASE`, `env.backup`,
`SHA256SUMS` verified before any change. The undo of the whole task is that backup's restore (`docs/OPS_VPS_SINGLE_HOST.md` §12.5, the
databases only); a posted, settled run has no undo by the product.

## 8. The timing

Started 2026-12-02T21:51:01Z. All times UTC.

| Phase | From–to | Duration | Of which |
|---|---|---|---|
| D0 preconditions, picture, inventory, backup | 21:51–22:14 | 23 min | the inventory subagent 14 min; the backup 22 s |
| D1 users, tool, adapted checks, script | 22:14–22:51 | 37 min | Release build 8 min, unit suite 8.5 min, architecture 7 s |
| D2 review, push, PR | 22:51–23:15 | 24 min | the independent review 13.5 min; two gitleaks findings fixed before the push |
| D3 the demo server | 23:15–03:06 | 3 h 51 min | users 10 min (with the Keycloak restart); regimes 4.4 min; accounts 5.6 min; October 3.7 min; November 3.8 min; the rehearsal 23:44–00:09 (25 min, three attempts; the product's own time about 6 min); X held again 1.8 min; the older checks 2 h 33 min and their reruns 16 min |
| D4 the script | 00:30–00:35 and 03:07 | (beside D3) | |
| D5 the report, the merge | 03:07– | | see the progress file's merge note |

- **Durations asked for:** account registrations 334 s (424 registered and verified, X's registered); classifications 259 s (500);
  attendance closes 221 s (October, 477) and 211 s (November, 475); the rehearsal cycle 25 min wall-clock including two fixes to the tool
  (the calculation itself 8 s, steps 9–15 5 min 25 s); CI: 23:14:52–00:15:58Z (61 min) and 00:26:19–01:29:37Z (63 min), both green.
- **Stand-stills:** none; every wait (CI, the checks, the rehearsal) was spent in the turn, on the next step.
