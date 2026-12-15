Started (UTC): 2026-12-15T10:28:30Z

# PLAN-73 progress — a movement's pay effect, applied once, through the salary-change applier (MOV-B)

## P0 — timing, keep-awake, preconditions, baseline (in progress)

- **Main folder:** `/home/omar/HRManagement` (the owner's Linux notebook).
- **Keep-awake:** `systemd-inhibit --what=sleep:idle --who=plan73 … sleep infinity`, PID 382429 (`artifacts/plan73/keepawake.pid`).
- **Power at P0:** `ACAD/online = 0` — **on battery** (said to the owner in one line); going on.
- **Network:** `getent hosts mcr.microsoft.com` answers. **Disk:** 233 G, 15 G free (94 %). **Load:** 2.13 at start; 8 CPUs; 15.7 GB RAM, 4.5 GB free, swap 3.0/4.0 GB used.
- **Preconditions:**
  1. No other session running: `list_sessions` shows every other session `isRunning: false` (PLAN-72's, PLAN-71's and older; AiBro's). The process list holds idle Claude Code processes of earlier sessions (cwd HRManagement and AiBro) — idle, not running. Started on `docs/plan-72-merge-note`, in the main folder.
  2. `git fetch origin`: `origin/main` = `9b551e2a`, the merge of PR #78 is first in `git log origin/main --merges --oneline -6`.
  3. Working tree clean (only the new progress file).
  4. `ssh -o BatchMode=yes hrm-vps whoami` → `hrm`; ED25519 host key `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto` (unchanged). The demo runs `9aa0aade1d53` (17 release images counted by tag in `docker ps`, + Seq/edge/keycloak/postgres/rabbit/clamav = 22 containers).
  5. `gh`: active account `omar2def`; `omardefdev` (owner, push rights) and `omardefdev-gif` signed in with `repo`, `workflow`. Pushes use the owner account's token per command; the active account is left as it is.
- **P-1:**
  - branch `feature/plan-73-mov-financial-effect` from `origin/main` (upstream unset so nothing pushes to `main` by mistake);
  - PLAN-72's merge note cherry-picked (`66503adc`), then `docs/plan-72-merge-note` deleted (its content identical on this branch);
  - **the plan file `docs/acceptance-plans/PLAN-73-*.md` is nowhere** (not on `origin/main`, on no local or remote branch, on no open PR's head): **this prompt is the specification**;
  - the prompt was pasted into the session: written to `docs/acceptance-plans/execution/PLAN-73-AGENT-PROMPT.md` and committed (`4d2c04e6`).
- **Open PRs (not touched):** #68 (FIX-WF46J), #42, #40, Dependabot's #2–#23.

### Demo readings (read-only, 2026-12-15T10:36Z, psql over ssh as the database superuser; `artifacts/plan73/demo-p0-*.txt`)

- `payroll_db`, agency `…0001` (the only one):
  - `PayrollAdjustments`: 171 rows, sum 18,000.00 — **none** whose reason starts with «نقل من», «تسجيل نقل», «بدل انتداب» or «انتداب لدى»;
  - `EmployeePayProfileHistories` with `ChangeReason LIKE 'Transfer-%'`: **none**;
  - `PayProfileChangeRequests`: 23, all `Source=1` (Api) `State=4`;
  - grades: 1 scale, 10 grades, all with a base (180,000 – 1,200,000); 425 active profiles, **all with a grade**;
  - runs (Regular): 1 Calculated, 5 Posted (frozen), 1 Approved (frozen), 41 Cancelled;
  - `SecondmentAllowancePercent` = **0.00 in every configuration** (the active `LAW_50_2004`, the inactive `CIVIL_SERVICE_2026`, `LAW_53_2021`, 22 `LAW_50_2004_CHK54` drafts); rounding `AwayFromZero`, 2 decimals.
- `hr_movements_db`, agency `…0001`:
  - transfers: 10 Pending, 70 Approved (50 of them `IsCancelled`), 10 Rejected — **no executed transfer**;
  - secondments: 4 Pending, 4 Approved, 8 Active, 4 Closed (12 activated by the demo seed, never through the saga);
  - `TransferFinancialImpacts`: 20 rows (salary 495,000, allowance 105,500, all with notes «أثر مالي ضمن سلم الدرجات» ×16 and «انخفاض بدلات مرتبط بالوحدة المصدر» ×4), on 20 Approved (not cancelled) transfers, each with a seeded execution record «تم تنفيذ النقل وتحديث الملاك» — **the demo seed's rows**, neither the execution's nor the free page's; none reached Payroll;
  - `MovementExecutionRecords`: 20 for transfers, none for secondments, loans or promotions.
- **The list for the owner (demo):** nothing was applied twice or at all — no movement adjustment, no transfer snapshot; the old secondment handler would have paid 0 (the percent is 0.00).

### Baseline (`reports/plan73-baseline.md`)

- Build 0 errors (508 s); the plan's unit filters 380/380 (11 s).
- **0.3 reproduced on PostgreSQL** (`Mov073TransferPayEffectPostgresTests`, 3 tests, red on `9b551e2a` for the reason, 44 s incl. build 62 s): transfer → base 500,000 (+100,000 in place), 4 adjustments = 100,000; secondment → 4 adjustments = 80,000; compensation → nothing undone (450,000 and 50,000 paid).
- Two read-only inventories (subagents, ~10 and ~12 min) — summarized in the baseline.
- **P-6's reading:** one version per employee per run, the *active* one, paid for its own window; a version starting after the period is paid the whole month → decision: P-6's «one version» branch (inside a month → from the next month's first day, the rest pending), and the run's snapshot takes, for an active version starting after the period, the version it replaced when that one was in force on the period's last day (narrow fix in P1, so a mid-month transfer is not paid the new base for its whole month).
- Duration of the baseline's reproduction and readings: 10:36Z (demo) → 12:10Z.

Finished (UTC): 2026-12-15T12:12:00Z

## Decisions (P0)

- **Phase boundaries:** the contract members a party command needs to carry the decision's date and the target grade come in P1 with the service (P1's prescribed Postgres test needs the target grade); P2.1 keeps the earlier-version handling, its counter, the saga's members and the inventory.
- **No active profile, no target grade:** «no change» with a reason (nothing is paid, so the transfer's HR side is not blocked); with a target grade the estimate refuses (the approval cannot pass) and the party faults.

## Next step

P1: `MovementPayEffect` + migration `MOV073_MovementPayEffects` (and the request's unit/regime columns), `MovementPayRules`, the applier's staging path with the unit and the regime (kind `Placement`), `MovementPayPlanner`, `MovementPayEffectService`, the consumers, the old handlers removed, the run's version selection, the tests.
