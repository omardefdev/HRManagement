# Task: PLAN-64 — The final settlement of a separation: an explainable calculation, its approval, and payment by order (SEP-E)

The deliverables:
- **A correct settlement:**
  - its service is counted from the real start of service (HR.Core's service record), not from the pay profile's last activation;
  - it follows a rule each service regime and separation type has in the legal framework's version — no value in code, and a missing rule is a visible failure;
  - it pays the last days, recovers what was paid beyond the effective date, and recovers the advances **once**;
  - a debt larger than the entitlement becomes a receivable on the employee, never a net cut to zero.
- **An explainable settlement:** one line per component with its basis, quantity, rate, amount, Arabic explanation and legal source; the inputs' snapshot and its fingerprint kept, so the same inputs give the same lines.
- **Control and separation of duties:**
  - no settlement is typed in a form;
  - the person who calculated or recalculated it never approves it, and the approver never asks for its payment;
  - it is paid only through PLAN-58's single payment path, by a payment order, and it is `Paid` only when the bank's settlement is confirmed;
  - its payment is held until the separation's clearance closes (D-SEP-5), and an estate's settlement is held.
- **AC-SEP-64a..i pass** on the production-like profile, required in CI, and the golden cases' table is ready for the legal and payroll signatures.
- **The demo server** runs it.

It runs in one session with no owner action: the owner asked the agent to merge, so you merge after green checks.

## How to run this task — read before anything else

This is a **single prompt for one session**. Run it as phases **P0–P9** in order. **There are no owner actions in this plan**: every decision is taken (see «Decisions»).

**Why this plan exists** (G-SEP-08, G-SEP-09 in `docs/FUN_002_SEPARATION_GAP_STUDY.md`; the end-of-service part of G-PAY-14 in `docs/PAY_001_GAP_STUDY.md`):
- **The inputs are wrong:**
  - the service years start at `profile.EffectiveFrom`, which every contract activation resets, and are divided by 365.25;
  - the leave balance is the effective year's remaining days only;
  - with no active pay profile, the settlement is skipped, and the party still acknowledges `payroll:settled`.
- **The calculation is hard-coded and lossy:**
  - the separation type does not enter it; fallback values (0.5, 5, 1.0, 30) sit in code; the regime's version silently falls back to the active one;
  - the net is cut to zero;
  - the advances are deducted twice — subtracted in the settlement and again as an `AdvanceFinalRecovery` deduction — while their original installments stay unapplied, so a rehired employee repays them a third time;
  - the last month is not paid: a run takes active profiles only, and nothing else pays the last days;
  - two other calculations exist (`CalculateEndOfServiceCommand`, with no caller; `PayrollEngine.CalculateEndOfServiceReal`).
- **There is no control:**
  - `EndOfService/Create` binds the entity from the form, so a user types the amounts;
  - the settlement has no `CreatedBy`, and the separation-of-duties check compares the approver with an `ApprovedBy` that is empty on a draft;
  - `MarkPaid` only changes the status: no payment order, no bank.
- **PLAN-54** (the legal framework's versions), **PLAN-56** (the run's state machine), **PLAN-58** (the single payment path), **PLAN-62** (the clearance and `ISeparationClearanceStatusChanged`) and **PLAN-63** (the separation's markers, Payroll's compensation, rehire) built what this plan needs. PLAN-65 (the rerun of wave 1) builds on it.

**One plan at a time** (owner, 2026-11-07): this session works alone, in the main folder. There is no second clone and there are no locks.
- **The main folder** is `/home/omar/HRManagement` on the owner's Linux notebook, where PLAN-53..63, FIX-CAREERS-REF and DEMO-PAY ran. If the owner opened this session elsewhere, that folder is the main folder: record it. A folder's path is never a reason to stop.
- **PLAN-63 is merged** (Preconditions).
- **CANDIDATE-NOTIFY was started and postponed by the owner** at its N0 step 2. Its local branch `fix/candidate-notifications` and its files are the owner's: never touch them.
  - If it is running, `BLOCKED:`.
  - If it merged before this plan, keep what it set up (its final report), and its server check joins the older ones (P8).
- **Idle Claude Code sessions of earlier plans** may show in the process list. An idle session is not a running one (PLAN-62's P0).

**Complete execution** (owner, 2026-11-12, standing since PLAN-51): the owner wants every plan carried out in full, however long it takes.
- Time is never a reason to skip, defer or allowlist anything.
- Only what the plan itself assigns elsewhere stays out: its «Out of scope».
- Where the plan speaks in general, this prompt makes it concrete, and all of it is in scope:
  - **the inputs** (§1, P-4): HR.Core's `service-record` endpoint, its policy and wiring; the service snapshot HR.Contracts takes at the execution (`SeparationLeaveBalanceCalculator`, the record's columns, the messages); Payroll's choice of profile;
  - **the rules** (§2, P-5): `EosRule` in the framework's version, the packs and their schema, the importer, the clone and the fingerprint (`HashSchemaVersion` 3), the interim rules of the legacy versions, the four old fields out of every calculation, the law53 pack;
  - **the calculation** (§2, P-6): `EndOfServiceCalculator` and its lines, `OverpaymentDetector`, the single advances ledger (`SettledBySettlementId`, the loader), `EmployeeReceivable`, the snapshot and its fingerprint, the duplicates removed;
  - **the governance** (§3, P-7): the settlement's fields, its revisions, `Create` removed, `RecalculateEndOfServiceCommand`, `ApproveEosSettlementCommand`, the state machine, the page;
  - **the payment and the hold** (§4, P-8): `RequestEosPaymentCommand`, the settlement's batch on PLAN-58's path, `SeparationClearanceStatusConsumer`, the estate's hold, `Paid` only from the batch's settlement, `MarkPaid` removed;
  - **what PLAN-63 left to this plan** (P-9): the compensation of the new statuses and markers, the previous episode after a rehire;
  - **the tests:** the plan's unit classes, its PostgreSQL class, its contract test, and what P-4..P-9 add;
  - **AC-SEP-64a..i** (P-11), required, with the fixture's options (P-10);
  - **the scripts** `sep064-validate.ps1` (with `-SelfTest`) and `sep064-legacy-settlements-report.ps1` (P-14);
  - **the documents** of the plan's Deliverables, the golden cases' table, and the «الحالة» lines of G-SEP-08, G-SEP-09 and G-PAY-14's end-of-service part (P-15);
  - **what this plan changes for older tests and server checks** (P-12), each with its meaning kept;
  - **from its first commit:** every new action names its policy and its org-scope stance, and every new or changed write validates an antiforgery token.

**Where this prompt departs from the plan's text** (each with its reason in the decisions, and in the final report):
- **A rule's regime is the service regime** — `law50`, `law53`, `special_banking` or `special_judiciary`, from the record's snapshot (`SourceLegalRegimeId`) — and the version it lives in is the one that governs the **effective date** for the record's payroll regime (P-5).
  - The plan names the key `(RegimeCode, SeparationTypeCode or "*")` but not where the regime comes from, and «today's» version would let a later version decide an earlier separation.
  - The two special regimes map to no payroll regime (`ServiceRegimeToPayrollMapper`). Their rules ride in the law50 pack, and the settlement reads the governing `LAW_50_2004` version for them — the payroll's default regime — naming that in its inputs. Nothing falls back silently.
- **The special regimes' rule follows D-SEP-2's principle:** both carry a pension (`covers_pension` in `docs/syr/service-regimes.json`), so no gratuity; the last days and the leave payout as for everyone. The plan's default names law50 and law53 only.
- **A rule's status is the framework's own** — `PayrollLegalValueStatus.Interim` with its STR-002 exception, as every value of a pack — not a new `ApprovedInterim`, which is the separation catalog's word for the same thing.
- **The legacy versions carry the interim rules too** (P-5): the code seed for a fresh installation, and the migration for an installation's existing v1 versions (the demo runs the seed's v1 `LAW_50_2004`, DEMO-PAY's report).
  - Without them every separation governed by a seed version would fault: every acceptance stack, the journeys, AC-SEP-60..63, the demo.
  - A v1 version carries no fingerprint to break, and the values are the packs' (a parity test).
  - A v2 version is never changed: a separation it governs faults until a version with rules governs it.
- **The four old end-of-service fields stay in a version's content** (P-5): so no v1 or v2 fingerprint changes. They lose their C# defaults and leave every calculation.
- **`HashSchemaVersion` 3 is v2's content plus the rules,** and nothing that asks «legacy or current» changes its answer for a v2 version (P-5): the engine runs a legacy version on its own path, and a v2 version must not become legacy.
- **The service start is the current episode's** (P-4): the earlier of the hire date and the first employment record for someone never separated; for a rehired employee, the start of his current episode. The plan's interruptions were empty when it was written; PLAN-63's rehire now makes a previous episode, which had its own settlement, and counting it again would pay its gratuity twice.
- **The service-record endpoint has its own controller and a named S2S policy for hr-contracts and payroll** (P-4). The plan puts it in `EmployeeLifecycleInternalController` under `HrCoreInternalS2S`; that controller's class policy is `HrCoreLifecycleS2S`, which admits no Payroll, and widening it is forbidden.
- **A recalculation reads HR.Core's service record again, and keeps the execution's leave balance** (P-7). The plan freezes the inputs at the execution (§1, «فلا تتغير المدخلات بعد التنفيذ»), and HR.Contracts has no internal API to ask again: opening one — its policy, a realm scope, its wiring — for one number is out of proportion.
- **The settlement's payment batch has no run** (P-8). PLAN-58's batch and order are bound to a run and a salary line, and the plan forbids a separate `FinalSettlement` run. So the batch and its order carry the settlement, and their run and line become optional — every reader of them adapted, from P0's inventory.
- **A new run of type `FinalSettlement` is refused** (P-6): the plan computes the last days inside the settlement, so PLAN-56's open «key of a `FinalSettlement` run» needs no key. The seeded and existing ones stay as history.
- **Free `CorrectionRecovery` deductions join the settlement** as recovery lines, marked like the advance installments (P-6): PLAN-56's readiness note — a leaver has no later run to take them.
- **No new persona** (P-10). `a-leaver-debt` is a copy of `a-leaver` given an advance larger than its entitlement on HR.Contracts' own path. A template's seeded advance is never copied (the fixture copies a template's unit and regime), so the persona would carry nothing a copy uses. `personas.json` stays at 73.
- **AC-SEP-64f's dual role needs no set-up:** `a-payroll-multirole` holds the processor's and the approver's roles already.
- **The scenarios' dates and months are the class's own** (P-11), from the payroll months registry (`testdata/acceptance/payroll-months.json`). The plan's 2026-05-20 was written in October, and a month of agency A is taken by one class at most.
- **AC-SEP-64g's «version without a rule» is one named SQL allowance** (P-10): a reversible change of a rule's key in the governing legacy version, undone in `finally`. Publishing a rule-less version would govern every later date of every class on the stack.
- **The golden cases' table is committed as a document** (`docs/fun-separation/sep064-golden-cases.md`, from the unit golden tests): D-QA-20 keeps evidence out of `acceptance-evidence/`. Each acceptance run keeps its own table in the PR run's artifact.
- **The evidence of record is the PR run's artifact** (D-QA-20): nothing is committed under `acceptance-evidence/AC-SEP-64/`.
- **The demo** gets the migrations, read-only checks and the legacy report's read (P-16). Nothing is executed, approved, recalculated, requested, paid or imported there.
- **The work is pushed and merged by you.** The plan's DoD says «local commits only; PLAN-35 is the owner's». The owner's standing instruction since PLAN-38 replaces that (P-18).

**Standing owner instruction on merges** (PLAN-38 to PLAN-63, FIX-CAREERS-REF, DEMO-PAY, PLAN-66 and PLAN-67): **you** push the release branch, open the PR, wait for the checks, and merge — but **only when every check is green** (P-18).
- **Never ask the owner whether to merge:** his instruction is the permission. Asking cost PLAN-51 2 h 09 min.

If something truly needs the owner (a Stop condition), write `BLOCKED:` and end the turn.

**At the end of every phase:**
1. Build: `dotnet build HRManagement.slnx -warnaserror`, 0 errors.
2. Run the phase's tests.
3. Check formatting on the files you changed (see «Lessons»).
4. Commit, using the phase's commit message.
5. Update **`reports/plan64-progress.md`** — your checkpoint. It contains:
   - phase status;
   - decisions (with reasons);
   - files changed;
   - test results;
   - server changes and their undo commands;
   - open issues;
   - the exact next step.

**If you are resuming:** at start, or after any context compaction or restart, read `reports/plan64-progress.md` and `git log --oneline -20` **first**. Continue from the recorded next step. Never redo a committed phase. Before any remote or server step, check `origin/main` and the server's running tag.

**Timing (mandatory, the owner compares plans):**
- The **very first action** of the session is to create `reports/plan64-progress.md`. Its first line is:
  `Started (UTC): <timestamp>`
  where the timestamp comes from `date -u +%Y-%m-%dT%H:%M:%SZ`.
- Every phase records `Finished (UTC):`.
- Every resume records `Resumed (UTC):` with the reason.
- Record the duration of:
  - the inventories, the image builds (the migrator's apart), the stack starts and the migrations' first run;
  - each acceptance run (each AC-SEP-64 run apart, the second one included), and each payroll run it calculates, posts or cancels;
  - the GHCR build and the deploy, and every GitHub Actions run.
- Record the time spent waiting for CI, and **any time the session stood still** (a stopped turn, the usage limit, the machine asleep or restarted, a full disk, a blocked port, GitHub), each with its cause.
- Never edit an earlier stamp.

**Economy mode** (the owner runs this session in Claude Code at `xhigh`). Economy is about tokens, never about doing less of the plan:
- Use **at most two subagents at a time**. Good uses: the P0 inventories, read-only (they return text; you write the files); the reference check before the first stack; root-causing separate failures.
- Run **one independent review**, before the push and the server phase, so that the server's images carry its fixes. Use a refuter only for findings rated high.
- If the owner switches the session's multi-agent mode on, use it for one read-only verification of the review's fixes, two agents at a time.
- Write long outputs (inventories, logs, trx files) under `artifacts/plan64/`. Read only the failing parts.
- Do not re-read large documents you have already read in this session; take notes in the progress file instead.
- Build the acceptance images once per code state. Run the unit and integration filters before a stack run, and rerun only the classes that failed.

**Long commands.** A foreground command that outlives the tool's time limit ends the turn. So:
- Run anything that can outlive the limit in the background or detached, with its log under `artifacts/plan64/`, and poll it. That covers the unit suite, the Testcontainers step, an image build, a stack start, each acceptance run, the local CI steps, the GHCR build and the server suites.
- **Keep every wait short: poll a background job with calls of about five minutes at most, never one call near the tool's limit.** PLAN-55 and PLAN-56 stopped three times during one long wait on a job, each stop ended only by the owner's «Try again». PLAN-57..63 polled in short calls.
- **A wait that returns is not the end of anything: the very next action is another wait or check, in the same turn.** A turn ends only with the final reply, `BLOCKED:` or `WAITING-CI:`. PLAN-61's one stop (about four minutes) was a turn that ended on a wait's output.
- Run **one heavy job at a time**: never an image build beside a host test run or a browser check (P-2).
- Stop a process **by its id**, never by a pattern: PLAN-53's watch loop killed its own shell with a pattern that matched itself, and PLAN-59's `pgrep -f` matched its own shell once.
- **Keep the progress file's next step exact before every long wait.** FIX-CAREERS-REF's process ended in the middle of a wait on its server chain, and the machine then rebooted: it stood still about four days, and resumed from its record.

**Waiting — for CI and for your own work.**
- **Never end the turn to wait** for CI or for work you started (a review, a build, a stack, a long check). Wait for it in the turn, as PLAN-49, PLAN-50 and PLAN-57..63 did.
- **For CI:** run `gh pr checks <n> --watch --interval 60` in the foreground with a time limit of about five minutes. When it returns because of the limit, run it again, until every check has finished. A call that returns at the limit is not a refusal: run it again.
  - **For the GHCR build** (P8): `gh run watch <id> --exit-status` blocks until the run ends; give it the same limit of about five minutes and run it again, or poll `gh run view <id> --json status,conclusion`.
  - Do not lean on a background watch whose end may never wake you: PLAN-52 stood still 4 h 51 min after its run had finished.
- **Then act at once:**
  - every check green → merge (P-18), with no question to the owner;
  - a red check → read its log as soon as it fails, without waiting for the other checks; fix it on the release branch, push that branch only, and wait again the same way.
- **A stage that failed from the environment** is rerun with `gh run rerun <id> --job <id>` **the same day**. The images artifact the stages share expires: FIX-CAREERS-REF's rerun four days later could not start. PLAN-62 reran a `CI` job a runner fault had broken (a corrupted assembly name in 34 tests that start PowerShell). Then push a commit, or close and reopen the PR, for a new full run, and record it.
- **Only if this app truly cannot keep you in the turn.** PLAN-51 ended its turn after opening the PR, believing the app would not let it poll, and then asked the owner whether to merge: the merge waited 2 h 09 min. In that case:
  1. End the turn with `WAITING-CI:` (see below), and ask nothing.
  2. On the owner's next message, whatever it says, check **once** with `gh pr checks <n>`.
  3. Every check green → merge at once. A check still running → wait for it in that turn, as above.
  4. Record the path you took, with the times. Do not use GitHub's auto-merge.
- **A run that never starts:** if the PR's run stays queued with no jobs for 15 minutes, look at GitHub's status page. During an Actions incident such a run can be neither cancelled nor rerun. Close and reopen the PR to start a new run on the same HEAD, as PLAN-50 did, and record it.
- **The app's controls:** if the owner turns on **Auto-fix** for the PR, its wake-ups are welcome, but they do not replace your waiting. Never use **Merge when ready**: it squashes, and you merge with `gh pr merge <n> --merge`. If the app's PR tools do not answer, read the checks with `gh`.
- **`WAITING-CI:`** ends the turn with a line that starts with `WAITING-CI:` and names the PR, the run id, its URL and the exact next step.
- Never merge on a guess.

**Blocking decisions.** When a "Stop" condition is hit:
1. Write `BLOCKED:` with the question and options.
2. Commit what is complete.
3. End the turn. **Do not guess.**

---

## Role

You are a senior .NET engineer for public-sector payroll and HR systems, in which ending a person's service must pay him exactly what the law in force says, once, and leave a trail an auditor can follow line by line:
- **end-of-service settlements:** service years by the calendar, the last days' pay by the framework's proration, the leave payout within a cap, a tiered gratuity where a regime grants one, the recovery of what was paid beyond the effective date, advances recovered once, a receivable when the debt exceeds the entitlement;
- **versioned legal frameworks:** published, immutable versions with a fingerprint, interim values that cite their exception, four eyes from the import to the publication, the version that governs a date;
- **payroll operations:** runs and their state machine, deductions and their single ledger, payment batches and orders, bank files, the confirmation of a settlement by two people, holds and their release;
- **separation of duties** in every act on money, and amounts that are calculated, never typed;
- **sagas and their parties** (MassTransit on PostgreSQL): a party that faults visibly, its compensation by marker, an event a service receives before the record it changes exists;
- **service-to-service calls** under named policies, scopes and a wiring file;
- **EF Core 10 with PostgreSQL:** tenant tables under forced row security, data migrations that lift `FORCE` per table and are proved as a non-superuser migrator, optimistic concurrency with `xmin`;
- **ASP.NET Core MVC behind the YARP gateway:** named policies, org-scope stances, antiforgery on every write;
- **acceptance tests on Docker Compose and in CI stage jobs,** with payroll months shared by many classes through a registry;
- **scripting:** PowerShell (ASCII, 5.1-compatible syntax, run by `pwsh` 7 here) and bash;
- **the GHCR release path.**

You work on the `HRManagement` repository on the owner's Linux notebook (P-2), signed in to GitHub with push rights, and you operate the demo server through `ssh hrm-vps`, as PLAN-36..63 did.

**Where things stand** when this prompt was written (2026-12-05):
- **`main` is `8e99e0c9`:** PLAN-63 merged through PR #66 at 2026-12-05T12:03:42Z (its release merge commit `61d2711d`); PLAN-62 through PR #65 at 2026-12-04T22:44:32Z; PLAN-61 through PR #64.
  - **PLAN-63's merge note is the local branch `docs/plan-63-merge-note`** on the owner's machine.
  - Read the note and `reports/plan63-final-report.md` (§3, §7, §9, §13, §14, §17, §18, §19).
- **The GHCR path is in force** (PR #58): the 17 release images are built in GitHub Actions and pulled by tag; **nothing is built on the server** (`docs/OPS_VPS_SINGLE_HOST.md`, «صور الإصدارات على GHCR»). The branch `ops/ghcr-release-images` and the worktree `/home/omar/HRManagement-ghcr`, if still there, are the owner's: never touch them.
- **The demo server runs PLAN-63's tag `61d2711d4d20`** (deployed 2026-12-05, previous `6c2989498f62`): your rollback target, on GHCR.
  - **Its deploy:** first attempt, 428 s (the pull 132, the start 195 with the bootstrap 79 and Keycloak's reconcile 31, healthy 19); downtime about 3 min 15 s; 16 containers healthy; the smoke 50 passed, 0 failed, 1 warning (the client-side port probe).
  - **Its disk:** PLAN-63 removed 119 images of seven release tags older than the one it replaced (15 → 55 GB free); 49 GB free after its deploy.
  - **Its last backup** is `/opt/hrm/backups/pre-plan63-20261205T085545Z`.
  - **What the earlier checks leave on every run** is listed in `docs/OPS_VPS_SINGLE_HOST.md`: never touch it.
  - **Its payroll framework:** `LAW_50_2004` is the seed's v1 version, published, in force since 2000-01-01 (DEMO-PAY's report). **DEMO-PAY's demo moves money:** take Payroll's picture just before the deploy.
  - **Its settlements** are `DemoPayrollSeeder`'s: typed amounts, a third each `Draft`, `Approved` and `Paid`, each with a seed separation id. They become legacy (P-7).
  - **Its separations:** 29 records — Draft 10; Executing 16, from the seed, with no saga row (PLAN-63 refuses their cancel); Cancelled 3. Nothing was executed there by PLAN-60..63.
  - **The sync with Keycloak is required there** (PLAN-62); its Keycloak runs in 1 GiB at about 950 MiB: admin work runs in a one-off container of its image, on its network.
- **PLAN-63 took about 12 h 40 min to its merge** (started 2026-12-04T23:23:44Z):
  - P0 39 min; P1–P3 1 h 32 min;
  - P4 about 3 h 50 min, with the reference check and three product gaps the rehire scenario found;
  - P5 about 1 h (the images and the migrator were built earlier, 23 min 16 s and 22 min 16 s);
  - P7 2 h 31 min: three runs of the local CI steps, the second broken by stale MSBuild nodes;
  - P8 2 h 42 min, of which 2 h 5 min the 95 older server checks (91 at first, 2 passed alone, the 2 known);
  - CI ran beside P8: run 47504797470 green (17/17), then the identity job's limit; one context compaction; no stop from the owner.
- **The owner's machine** (PLAN-53..63 progress files):
  - Linux 6.14, 8 CPUs, 15 GB RAM with a 4 GB swap; PowerShell 7.7 at `~/bin/pwsh`, with `~/bin/powershell` linked to it as CI has; .NET SDK 10.0.400;
  - `/` is 233 GB, with 9 to 50 GB free across the last ten plans (11 GB at PLAN-63's start: its build cache, 23.3 GB, was pruned by id). Docker also holds other projects' images, containers and volumes, and the owner's dev containers: never touch them;
  - images are built one service at a time from local base images (PLAN-63: 16 services in 23 min 16 s); **the migrator image through `docker compose build`** (22 min 16 s; no buildx here, so the job's `docker build` cannot read `COPY --exclude`);
  - a prod-like stack starts in 13.5–16 min; the Testcontainers step takes about 17.5 min; the local CI steps 44–47 min; a solution build 8 min;
  - **`scripts/ci-local.ps1` cannot run there:** the same `scripts/ci/steps.json` runs natively with `scripts/ci/run-steps.sh --all` in a fresh clone of HEAD, every step not run named, and `scripts/plan035-prepush.ps1` accepts those by name;
  - **its compiler servers go stale** (Razor parse errors on unchanged files), and **a host-side build's MSBuild nodes attach to the clone's builds** (PLAN-63's second clone run): run the local CI steps with `UseSharedCompilation=false`, `UseRazorBuildServer=false`, `MSBUILDDISABLENODEREUSE=1` and `DOTNET_CLI_USE_MSBUILD_SERVER=0`, run `dotnet build-server shutdown` before them and after such a failure, and stop a leftover node by its PID;
  - **the owner's dev container `hrm-keycloak` restarts about every minute:** Chromium then meets `ERR_NETWORK_CHANGED`, and stalls over HTTP/3. The browser checks launch Chromium without QUIC, probe page by page (`Ux067PageProbe.ProbeEachAsync`), and never run beside a build. **Never confuse the owner's containers with the acceptance stack's;**
  - **its memory:** with a prod-like stack up, about 3 GB are left (PLAN-60's unit builds were killed then). PLAN-55's and PLAN-59's starts failed under load with the swap full; PLAN-62's AC-OPS-39f hit a segfault under load;
  - a full unit run was once aborted by a test host crash; it passed when rerun with `--blame`;
  - port 22 reached the server without the VPN, but refused this machine for 8 minutes after many ssh connections (PLAN-56); `kubectl` is absent (`Ac42i` fails locally only); the job's Chromium step uses `--with-deps` (sudo): use the Chromium in `~/.cache/ms-playwright`.
- **The side PRs** about the E2E Playwright install (#40, #42) and Dependabot's PRs, if still open: never touch them. `main` is strict, so if one merges before your PR, you merge `main` and wait for a rerun.
- **CI today:**
  - a PR run has 17 checks (about an hour). One acceptance stage can be rerun alone (`gh run rerun <id> --job <id>`), while its images artifact lives;
  - the required checks on `main` are `CI`, `CodeQL`, `Gitleaks`, `E2E` and `Acceptance`. The last step of `Acceptance` («Every stage job succeeded») fails when the image build or any stage failed;
  - a commit that leaves the code tree unchanged reuses the PR's green run;
  - **the acceptance stage jobs** are the `stageJobs[]` of `tests/acceptance/ci-scope.json`, mirrored by the `acceptance-stage` matrix of `.github/workflows/ci.yml`, each with a time limit by QA-066's rule (about 1.5 times the measured duration):
    - `lab-main` 35 and `lab-rest` 30;
    - `prodlike` 65: the groups `journey`, `main`, `isolated` and `s2s42` on one stack. It took 40 min 35 s on PR #66, and about 52 min in the nightly run of 2026-12-04;
    - **`prodlike-identity` 40:** the groups `identity` (`AcSep62AccessClearanceTests`) and `compensation` (`AcSep63SagaCompensationTests`) on a stack of their own, 25 min 26 s on PR #66; `prodlike-final` waits for it;
    - `prodlike-cycle` 27 (`AcPay59FullCycleTests` on a stack of its own), `prodlike-final` 60, `prodlike-policy` 25, `leastpriv` 20, `meta` 60.

    Each job starts its own stack. **The acceptance project runs one class at a time,** in an order that changes from run to run;
  - **the prod-like groups:** `journey` (it hires people into agency A first); `main` (19 classes); `isolated` (8 classes, **each alone in its own test process**); `identity`; `compensation`; `s2s42`, `cycle`, `final`, `pol49`, `leastpriv`;
  - **the payroll months registry** (PLAN-59): `testdata/acceptance/payroll-months.json` names every class's months of agency A by stack (`prodlike-main`, `prodlike-cycle`, `lab-main`), with three rules (D-PAY-22, `current-month`, `current+2`). `AcceptancePayrollMonths` reads it; `Pay059PayrollMonthsRegistryTests` and `scripts/pay059-validate.ps1` refuse two classes on one month of one stack. The seed posts 2025-08..2026-07 and holds one run per status (Correction or FinalSettlement) from 2026-08 to 2027-02. `PayrollCycleDriver` drives a month on the products' screens (AC-PAY-59);
  - **D-QA-20:** the evidence of record is the PR run's artifact `acceptance-evidence`. Nothing of a local run is committed;
  - **the build and test steps live in `scripts/ci/steps.json`;** `CiStepsParityTests` keeps `ci.yml` in line with it. The Testcontainers step's filter is `Category=Testcontainers&Category!=ObjectStorage`;
  - **red on `main` and not this plan's:** `scripts/pol049-validate.ps1` and `scripts/acceptance-baseline-validate.ps1`. Record their state before and after; do not chase them.
- **From PLAN-40..63** (their final reports and readiness notes):
  - **PLAN-40 (D-40-6), `PartyAckFlow`:** a transient failure with retries left rethrows and publishes nothing; a business failure, or the last attempt, rolls the party's work back to a savepoint and publishes `*PartyFaulted` once.
  - **PLAN-53, PLAN-55:** `PayProfileWritersTests` names every writer of a pay profile (six), and fails on a new one or a named one that no longer writes; `EmployeePayProfileRules.CreateHistorySnapshot`; bank accounts are verified by a second person and pinned on a run's lines; a line with no pinned account gets a `Held` order (`NO-ACCOUNT`).
  - **PLAN-54:** the legal framework's versions (`PayrollConfiguration`): imported from a pack (`docs/syr/payroll-framework-packs/`, `schema.v1.json`), or cloned; approved, attested and published by different people; each governed value carries its legal reference and status (`Signed`, or `Interim` with its STR-002 exception); `HashSchemaVersion` 1 (legacy, no verified fingerprint, the engine's legacy path) or 2 (the four tables and the field sources in the fingerprint); `PayrollInterimGate` refuses an act on a version whose exception expired.
  - **PLAN-56:** the run's state machine; the live-period index covers regular runs only, and **«the key of a `FinalSettlement` run» was left to this plan**; a correction's recovery for someone who left has no later run to take it.
  - **PLAN-57:** the outbox guard matches a marked method by its name; every published type is in `docs/EVENT_PUBLISHER_INVENTORY.md`.
  - **PLAN-58:** `PaymentBatchIssuer` is the only maker of a batch and its orders; **its comment and `Pay058SinglePaymentPathArchitectureTests` already name this plan's final settlement as the issuer's second caller**; a batch leaves only through `process` and `submit-held` (the fraud scan, the gate, the bank file); `ack` by one person; the settlement and the rejection by four eyes (`BatchSettle`, `BatchReject`, decided by a second person); **`Settled` is «paid»**.
  - **PLAN-59:** the production-config cycle by HTTP alone, one person per role; the months registry.
  - **PLAN-60, PLAN-61:** the record and its execution; the catalog (a resignation's notice, a death's certificate); the record's snapshot of the service regime (`SourceLegalRegimeId`, `PayrollRegimeCode`).
  - **PLAN-62:** the clearance (`SeparationClearanceItem`; the record's `SeparationClearanceStatus` `NotStarted`, `Open`, `Closed`), and `ISeparationClearanceStatusChanged`, **which nothing consumes yet**; the fixture's `AccountAsync`, `CustodyAsync`, `DeviceAsync`, `InsuranceAsync`.
  - **PLAN-63:**
    - nine mandatory parties, HR.Contracts first; the saga's mode, late and stale acknowledgements, the compensation by marker;
    - **Payroll:** the closed profile carries `DeactivatedBySeparationId`; the separation's deduction carries `SourceReference=SeparationRecordId={id}`; its compensation (`CompensateSeparationCommand`) reactivates the profile, rejects the unapplied deductions, cancels a `Draft` settlement, and faults on an approved or paid settlement, an applied deduction or a newer profile;
    - **rehire** (`EmployeeLifecycleService.Rehire`; the hire's link; a new episode: a pending employment record in HR.Core, a new appointment and contract in HR.Contracts); the previous episode untouched;
    - `ISeparationClearanceStatusChanged` is published at a cancel too;
    - the fixture's `HistoryAsync`, `RequestsAsync`, `CardAsync`, `FreePositionAsync`; its allowances live in the class, never in the shared fixture (PLAN-60's and PLAN-61's validators refuse SQL there beyond their own named ones).
- **The code today** (read on `8e99e0c9`; the plan was written on 2026-10-30, before PLAN-54..63 changed these files, so find code by its content, not by the plan's line numbers):
  - **The settlement** (`Payroll.Domain/Entities/EndOfServiceSettlement.cs`): a `BaseEntity` with `EmployeeId`, `SeparationRecordId`, `ServiceYears`, `BaseSalary`, `LeaveBalancePayout`, `GratuityAmount`, `OtherCompensation`, `TotalDeductions`, `NetSettlement`, `Status`, `CalculatedAt`, `ApprovedBy`; no lines, no inputs, no creator.
    - `EosStatus`: `Draft`, `Approved`, `Paid`, `Cancelled`, **stored as text**; a unique index on `SeparationRecordId` (not null).
  - **The calculations:**
    - `EndOfServiceCalculation` (`Payroll.Domain/Services/`): service years by 365.25; a gratuity with fallbacks 0.5, 5 and 1.0; a leave payout with a fallback divisor 30; the net `Math.Max(0, …)`;
    - `PayrollEngine.CalculateEndOfServiceReal`;
    - `CalculateEndOfServiceCommand` and its handler (`Payroll.Application/Features/EndOfService/EndOfServiceHandlers.cs`), with no caller; the old tests `PayrollEngine_CalculateEndOfServiceRealTests` (in `Phase7_BusinessLogicDepthTests.cs`) and others in `Phase2Tests.cs`.
  - **The separation's handler** (`HandleSeparationCompletedHandler`, in `Payroll.Application/Features/InboundEvents/InboundEventHandlers.cs`), run by Payroll's party (`SeparationPartyConsumer`, in `PayrollEventConsumers.cs`):
    - it returns when a settlement of the separation exists;
    - with an active profile: a history snapshot, the profile closed (`EffectiveTo`, `IsActive=false`, `DeactivatedBySeparationId`), the outstanding approved `AdvanceRecovery` deductions summed, the configuration resolved by `PayrollRegimeCode` **or the active one** (`ResolveConfigurationAsync`), a `Draft` settlement from `profile.EffectiveFrom`, an `AdvanceFinalRecovery` deduction for the outstanding sum (with PLAN-63's `SourceReference`);
    - with none: nothing but a zero `PayrollAdjustment` — and the party acknowledges `payroll:settled`;
    - `ReactivateClosedProfileAsync` (PLAN-63's compensation) lives in the same class (the writers' ceiling).
  - **The command and the page** (`EndOfServiceController`): `Index` (org-scoped by the active profile), `Details`, `Create` GET and POST (`PayrollProcess`, binds the entity), `Approve` (`PayrollApprove`), `MarkPaid` (`PayrollPost`); `ApproveEosSettlementCommand` refuses only an approver equal to `ApprovedBy`; `MarkEosSettlementPaidCommand` sets `Paid`.
  - **The policies:** `PayrollProcess` and `PayrollApprove` by `PayrollPolicyRules`; `PayrollPost` (`hr-admin` excluded in production since PLAN-51, `payroll-poster`).
  - **The framework** (`PayrollConfiguration`): `RegimeCode` (default `LAW_50_2004`), `HashSchemaVersion` (`LegacyHashSchemaVersion` 1, `CurrentHashSchemaVersion` 2, `IsLegacyFramework`), the four end-of-service fields with C# defaults (`EosGratuityRateFirstPeriod` 0.5, `EosGratuityFirstYearsThreshold` 5, `EosGratuityRateAfterThreshold` 1.0, `LeavePayoutDailyDivisor` 30), its tables (`TaxBrackets`, `StatutoryDeductions`, `Holidays`, `PriorityRules`, `FieldSources`).
    - **The engine runs a legacy version on its own path** (`PayrollRules.Apply`: `ApplyLegacy` or `ApplyFromVersion`);
    - readers of «current or legacy»: `PayrollFrameworkGovernance`, `PayrollFrameworkIndicators`, `CreateFundingDecisionCommand`, `PayrollConfigurationVersioning`, `PayrollConfigurationHashService`;
    - the four fields are governed values: the validator, the mapper, the field sources, the clone, the hash, the edit page and its view models;
    - **the seed** (`Payroll.Web/Program.cs` → `PayrollRegimeSeed`): when no configuration exists, v1 versions of `LAW_50_2004` (active), `LAW_53_2021` and `CIVIL_SERVICE_2026`, published, effective 2000-01-01;
    - **the packs:** `law50-interim.json` only (its values `Interim`, citing `EX-STR2-LAW50-UNCERTIFIED` or `EX-STR2-TAX-INTERIM`), validated by `PayrollFrameworkPackValidator` (an `Interim` value must cite an exception id), mapped by `PayrollFrameworkPackMapper`;
    - the governing version: `PayrollConfigurationVersioning.ResolveGoverning(candidates, day, regime)`; the repository's `GetConfigurationByRegimeCodeAsync` and `GetActiveConfigurationAsync` ask for **today**.
  - **The regimes:** `docs/syr/service-regimes.json` has `law50` (GOSI), `law53` (GOIP), `special_banking` and `special_judiciary`, all `covers_pension`; `ServiceRegimeToPayrollMapper` maps `law50` → `LAW_50_2004` and `law53` → `LAW_53_2021`, the special regimes to nothing; the separation's record keeps `SourceLegalRegimeId` and `PayrollRegimeCode` from its first execution (`SeparationRegimeValidationService.Snapshot`).
  - **The interim exceptions:** `docs/STR_002_CONFLICT_EXCEPTION_REGISTER.md` and `docs/str-legal/control-catalog.json` (`EX-STR2-TAX-INTERIM`, `EX-STR2-LAW50-UNCERTIFIED`, …, expiring 2027-01-31); `scripts/str002-control-catalog-validate.ps1`. None names law 53.
  - **The inputs at the execution** (`ExecuteSeparationCommand`, in `SeparationRecordHandlers.cs`): `SeparationRecordSupport.ComputeAnnualLeaveRemainingAsync` (the effective year's annual balance, `TotalEntitlement − Used`) → `StartSeparationSagaAsync(…, remainingLeaveDays, sourceLegalRegimeId, payrollRegimeCode, decisionNumber)`.
    - `IStartSeparationSaga` and `IExecuteSeparationParty` carry `RemainingLeaveDays`, `SourceLegalRegimeId`, `PayrollRegimeCode`, `DecisionNumber` (`=> null`), `SchemaVersion => 3`;
    - a past effective date is allowed (only the notice is checked against the request's date); the effective date may not precede the linked contract's start.
  - **HR.Core:** `Employee.HireDate`, `EmploymentRecord.StartDate`; `EmployeeLifecycleInternalController` (`api/internal/employees`, class policy `HrCoreLifecycleS2S`: hr-contracts and hr-movements); `HrCoreInternalS2S` admits hr-contracts, hr-movements and payroll; both on scope `hr-core.lookup`; svc-payroll already calls HR.Core (`hr-core.lookup.by-ids`, `hr-core.service-regime.payroll-blockers` in `deploy/wiring/service-wiring.json`).
  - **HR.Contracts' leave balances:** `LeaveBalance` (`Year`, `TotalEntitlement`, `Used`, `Remaining`); **HR.Contracts exposes no internal API**.
  - **The ledger:** `DeductionRecord` (`DeductionType`, `Amount`, `DueDate`, `AppliedInRunId`, `ApprovalStatus`, `SourceReference`); `AdvanceRecovery` installments from `HandleAdvanceApprovedHandler`; `CorrectionRecovery.DeductionType`; `PayrollPartitionInputLoader` loads a run's deductions (`AppliedInRunId` null or this run's, approved, due by the period's end).
  - **The payment path** (PLAN-58): `PaymentBatch.PayrollRunId` and `PaymentOrder.PayrollRunId` / `SalaryLineId` are required; `PaymentBatchSource` (`Legacy`, `PayrollRunPosted`, `Seeded`); `PaymentBatchIssuer.IssueAsync(run, lines, source)` refuses any source but `PayrollRunPosted`; `ProcessPaymentBatchHandler` reads the batch's posted run (`PaymentBatchSod.RefusalAsync`, the run's fraud scan, `IPaymentDisbursementGate`, `PaymentBatchSave.CommitSendingAsync`); `SettlePaymentBatchHandler` is called from the four-eyes decision only; about 45 Payroll files read a run id, among them `PaymentOrderService`, `PaymentBatchFileWriter`, `BankAccountPinning`, `HeldOrderRepinning`, `PaymentBatchLedger`, `PaymentBatchesController`.
  - **The runs:** `PayrollRunType` `Regular`, `Correction`, `FinalSettlement`; `PayrollRegimeGovernance` treats `FinalSettlement` like `Regular`; the acceptance seed holds `FinalSettlement` runs (2026-08..2027-02).
  - **The clearance:** `SeparationClearanceConsumer` and the finalized consumer publish `ISeparationClearanceStatusChanged` (`SeparationRecordId`, `EmployeeId`, `Status`, `OpenItems`, `ChangedAt`); its first event may reach Payroll before the settlement exists.
  - **The personas:** `payroll-processor`, `payroll-approver`, `a-payroll-approver-2`, `a-payroll-poster`, `a-payroll-reverser`, **`a-payroll-multirole`** (processor, approver and poster), `a-contracts-checker`, the templates `a-leaver` (law50) and `a-leaver-53` (law53) — 73 in all.
  - **The fixture** (`AcceptanceLeaverFixture`): `CreateAsync` makes a copy on HR.Core's form (its `HireDate` a field of that form; today two months back by default), its regime (a law53 copy has no contract), its contract; then `AccountAsync`, `CustodyAsync`, `DeviceAsync`, `InsuranceAsync`, `CardAsync`, `HistoryAsync`, `RequestsAsync`, `FreePositionAsync`.
  - **The documents:** `docs/PAYROLL_CONFIG_VERSIONING.md`, `docs/FUN_002_JOURNEY_MATRIX.md`, `docs/FUN_002_RECONCILIATION_CHECKLIST.md`, `docs/EVENT_PUBLISHER_INVENTORY.md`, `docs/MESSAGE_EVENT_MATRIX.md`, `docs/OPS_VPS_SINGLE_HOST.md`.
  - **STR-002:** the interim exceptions expire on 2027-01-31, and the dashboard has warned since 2026-12-02. Every rule of this plan is interim; record the date.
- **Lessons for every plan:**
  - **A data change in a migration on a tenant table is invisible under forced row security** to `*_migrator` (PLAN-43). Lift `FORCE` inside the migration for each statement, on each table it reads or writes, as SEP060 and SEP063 do, and prove it as the migrator. This plan's migrations change data (P-5, P-7).
  - **Testcontainers connects as a superuser,** so it cannot show a row-security defect. Prove such things as a non-superuser role.
  - **A migration test that seeds through today's model breaks when a later plan adds a column** (PLAN-63's IAM-052 and LVA-057 tests): seed an older migration's schema with SQL of that schema.
  - **A new PostgreSQL test uses the connection strings of `PostgreSqlFixture`,** whose idle connections close after seconds. Make sure CI's Testcontainers filter picks up your new classes.
  - **The prod-like stack runs `ASPNETCORE_ENVIRONMENT=Acceptance`,** so it does not load `appsettings.Production.json`. A value in a Production file must be mirrored in `docker-compose.acceptance-prodlike.yml`.
  - **Personas:** a persona change needs `scripts/acceptance-reset.ps1` before the first start; never write `personas.json` while an image is building. This plan adds none (P-10).
  - **The classes of an acceptance group run one at a time in an order that changes from run to run.** A class never relies on what another class did, and leaves nothing that changes another class's work: here, no payroll run left live in a month it does not own, no framework version published, no rule changed, no batch left in flight.
  - An EF migration file must not carry a byte order mark: the format gate refuses it (PLAN-45).
  - **Formatting:** before every commit, run `dotnet format whitespace HRManagement.slnx --verify-no-changes --no-restore --include <the files you changed>`. CI runs the full check.
  - **Acceptance tests:**
    - a test posts the URL and the token the page renders (PLAN-44); an API write needs the antiforgery token (PLAN-47, PLAN-53);
    - an approval title holds no long number (PLAN-60): test names use letters;
    - **run a read-only reference check of the class's paths, fields and texts against the source before the first stack** (PLAN-57): PLAN-63's found eight defects;
    - **read a state only after the event that makes it** (PLAN-62's and PLAN-63's CI found reads between two steps of one flow), and **read a counter again within a window** (the exporter's scrape cache);
    - **a test that calls a method by reflection fills no optional parameter** (PLAN-63's SYR-006 fix).
  - **CI builds Release, where a nullable warning is an error** (PLAN-58's `bc4703ce`): run `dotnet build HRManagement.slnx -c Release -warnaserror` before the push.
  - **The stage jobs' limits follow QA-066's rule:** a class added to a group adds its time; measure and set the limit.
  - **CodeQL runs in CI only:**
    - a new POST or PUT without `[ValidateAntiForgeryToken]` fails `cs/web/missing-token-validation` (PLAN-53). So does an existing one that starts to write something new (PLAN-56): give it the token check, and update its clients;
    - a value whose name reads as sensitive (account, password, secret, token, national number) that flows into a log, an audit text or a stored field fails `cs/cleartext-storage-of-sensitive-information` (PLAN-55): name things by what they are — a bank account's id, never its number;
    - a log line that writes a value built from the request or a message is `cs/log-forging`;
    - never answer CodeQL with a baseline entry or an ignore attribute.
  - **Gitleaks reads every commit of the branch:** a literal that looks like a key fails the check even if a later commit removes it (PLAN-56). Never write such a literal; never rewrite history after a push.
  - **The outbox guard matches a marked method by its name** (PLAN-57): two methods with one name confuse it. A new publisher or consumer of a type needs its row.
  - **A consumer runs in its inbox's transaction** (MSG-040): an exception rolls back everything it saved. A status meant to survive a failure commits on the last attempt, as `PartyAckFlow` does (PLAN-40).
  - **The bus runs up to eight messages of one endpoint at once:** never rely on the order of two messages; make each step idempotent and limited by its key.
  - **PowerShell 7's `Invoke-RestMethod` returns a JSON array as one object in a pipeline** (PLAN-61): unroll the items before counting, and test with 0, 1 and 2.
  - **A read-only subagent cannot write files** (PLAN-61): it returns its findings, and you write them.
  - **AC-INT-37b needs the prod-like journey to have run** (PLAN-61): locally, run `journey` before the isolated classes.
  - **The machine** (P-2): the disk (PLAN-53 filled it once; PLAN-63 started at 11 GB); its memory under a stack start and with a stack up; stale compiler servers and MSBuild nodes; never delete build outputs while a step uses them; helpers outside the tree; never change `~/.ssh/config` in the middle of a run; after the host sleeps, the Docker VM's clock may lag (PLAN-50).
  - **A monitor's filter must be line-buffered** (`grep --line-buffered`): PLAN-60 missed a stack's end for 19 minutes.
  - **The session may stand still.** Keep the progress file's next step exact, and go from the pre-push check straight to the push and the PR, in the same turn. Commit the PR's description before the pre-push check: the check compares its commit with HEAD (PLAN-60).
  - **The server:**
    - **the GHCR path** (PLAN-58): images are built in GitHub Actions from a pushed branch, so the push comes before the server phase; nothing is built on the server; a rollback pulls an earlier tag from GHCR;
    - **keep ssh connections few:** never poll in a tight ssh loop (PLAN-56's 8-minute refusal);
    - **run the older server checks class by class, and the browser tours one at a time, each under `--blame-hang-timeout 20m`** (PLAN-59: a tour that hung silently cost 39 minutes and a rerun of 27 checks);
    - **a deploy may stop at `keycloak-reconcile` after PostgreSQL is recreated** (PLAN-40, PLAN-54, PLAN-56), leaving the application containers created and not started: run the same deploy again at once;
    - **Keycloak admin work on the demo runs in a one-off container of Keycloak's image on its network,** never inside the Keycloak container (DEMO-PAY, PLAN-61..63);
    - the server suites write into the committed `acceptance-evidence/` and `reports/`: restore those files, or move them under `artifacts/plan64/vps/` (PLAN-48);
    - a server check cleans up what it leaves open, and decodes a page before it compares Arabic text (PLAN-49);
    - **Production and the demo keep the password grant closed:** a script that signs in there uses a signed-in session's cookie or a bearer token (PLAN-55);
    - **when a plan changes what an older server check counts or who may act, that check is adapted, its meaning kept** (PLAN-58's `64dfffff`, PLAN-60's `AcWf43VpsChecks.cs`, PLAN-63's `AcSep60VpsChecks.cs`);
    - in a psql concatenation, `||` with a `NULL` gives `NULL`: use `coalesce` (PLAN-58);
    - **the older server checks are 100:** PLAN-63's 95 and its 5. These fail or flicker from this machine only (PLAN-55..63, FIX-CAREERS-REF, DEMO-PAY). Record them, rerun them alone, and do not chase them:
      - `AC_POL_47_vps_the_migration…` (it reads a file lost with the formatted Windows machine);
      - `AC_POL_49`'s migration check (two policy drafts PLAN-59's checks left);
      - `AC_WF_46` (it reads a 5,000-line tail of a log that grows fast under the checks): it passes alone just after a sweep cycle;
      - `AC_OPS_39_vps_e_Keycloak…`, and `AC_OPS_36e` on this machine's TLS flickers;
      - the browser tours, and AC-IAM-53's, AC-PAY-58's and AC-UX-67's screens, on `ERR_NETWORK_CHANGED`.
  - **Before the push, and before any fix pushed to the release branch:**
    - run the unit suite (its tests scan every source file) and the format check. After a test host crash, rerun it with `--blame`;
    - compare the seeded counts of `scripts/acceptance-verify.ps1` on your local stack, by psql;
    - run the full Testcontainers step on the host with CI's filter.
  - **The E2E suite runs in CI only.**
  - **The architecture project's first run after a build** takes about 2 min 25 s, outside the tests (PLAN-51).
- **Practical notes:**
  - Bash heredocs containing Arabic fail in this environment: edit Arabic text with the Edit or Write tools, or a script that reads and writes UTF-8 without a byte order mark.
  - The acceptance services have no container health check: readiness means `/health/ready`.
  - Damascus is UTC+3 all year: between 21:00 and 24:00 UTC its date is already tomorrow's. A separation's dates and a payroll month are Damascus's (PLAN-61, `AcceptancePayrollMonths.Today`).
  - Money is `decimal` everywhere; no `double` in a calculation (the plan's rule 2).
  - In this prompt's tables, `\|` stands for `|`.

## Read first (mandatory)

1. **The specification:**
   - `docs/acceptance-plans/PLAN-64-sep-final-settlement.md` — **the plan; it is the specification.** Where this prompt deviates from it, this prompt wins, and the deviation goes into the final report.
   - `docs/FUN_002_SEPARATION_GAP_STUDY.md` (G-SEP-08, G-SEP-09) and `docs/PAY_001_GAP_STUDY.md` (G-PAY-14).
2. **These reports:**
   - `reports/plan63-final-report.md` (§3, §7, §9, §13, §14, §17, §18, §19) and its merge note;
   - `reports/plan62-final-report.md` (the clearance), `reports/plan61-final-report.md` (the catalog, the regime's snapshot);
   - `reports/plan54-final-report.md` (the framework), `reports/plan55-final-report.md` (accounts), `reports/plan56-final-report.md` (the run, its readiness note for this plan), `reports/plan58-final-report.md` (the payment path, its readiness note), `reports/plan59-final-report.md` (the cycle, the months registry), `reports/demo-pay-final-report.md`.
3. **These documents:**
   - `docs/PAYROLL_CONFIG_VERSIONING.md`, `docs/STR_002_CONFLICT_EXCEPTION_REGISTER.md`, `docs/syr/service-regimes.json`, `docs/syr/payroll-framework-packs/` (the schema and the pack);
   - `docs/FUN_002_JOURNEY_MATRIX.md`, `docs/FUN_002_RECONCILIATION_CHECKLIST.md`, `docs/EVENT_PUBLISHER_INVENTORY.md`, `docs/MESSAGE_EVENT_MATRIX.md`;
   - `testdata/acceptance/payroll-months.json`;
   - the rows D-SEP-2, D-SEP-3, D-SEP-5, D-PAY-7, D-WF-1, D-51-2, D-S2S-4 and D-QA-20 of `docs/OWNER_DECISIONS_REGISTER.md`.
4. The code named in «The code today».
5. `docs/CI_AND_TESTING.md` (the local policy) and `docs/OPS_VPS_SINGLE_HOST.md` (the GHCR path, the disk).

## Preconditions (check in P0; `BLOCKED:` if any fails)

1. **No other session is running** (a plan's, or CANDIDATE-NOTIFY's; idle ones do not count), and you are in the main folder (see «How to run»), on `main` or on `docs/plan-63-merge-note`.
2. **`git fetch origin`**, and `origin/main` holds PLAN-63: the merge of `release/plan-63` is in `git log origin/main --merges --oneline -4`.
3. **The working tree is clean,** except for these, which may be present:
   - the owner's local edits to `global.json` and `tmp-vendors.html`, if any;
   - git-ignored files (`artifacts/`, `.env`, the local key rings of the dev scripts);
   - untracked prompt files under `docs/acceptance-plans/execution/`, this one included.

   Anything else uncommitted: leave it untouched, record it, and go on if it does not touch this plan's files. `BLOCKED:` only if it does. Restore any test-rewritten `testdata/*/out/*.json` with `git checkout -- testdata/*/out`, and any locally rewritten evidence with `git checkout -- acceptance-evidence; git clean -fd acceptance-evidence`.
4. **`ssh -o BatchMode=yes hrm-vps "whoami"` prints `hrm`.** The ED25519 host key is still `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto`; never bypass host-key checking.
   - **If port 22 is blocked** from the owner's network, this precondition does not stop P0. Record it, take the server's read-only picture at the start of P8, and go on with the local phases.
5. **`gh auth status`** shows an account with push rights to `omardefdev/HRManagement` and the `repo` and `workflow` scopes (P8 starts `deploy.yml`).
6. **Today is before 2027-01-31** (STR-002), or the owner renewed the interim exceptions.

## Decisions — already taken (no owner questions)

The owner accepted the plan's defaults on 2026-10-31 (the wave 1 survey; the rows of `OWNER_DECISIONS_REGISTER.md`; the six legal decisions as adjustable settings whose values come from the official text). If the owner changed one in a message before P0 starts, his message wins; record it.

- **D-SEP-2 / D-PAY-7, the rule per regime and type:** rules in the framework's version (PLAN-54), interim: `law50` no gratuity (a pension); `law53` a tiered gratuity at today's interim values (0.5 / 5 / 1.0); for everyone the last days' pay and the leave payout. No rule in code: a missing one is a visible failure. The special regimes as D-SEP-2's principle says (Departures).
- **D-SEP-3, the leave payout:** `LeavePayoutMaxDays` in the rule (`null` = no cap, shown with the badge «بانتظار التصديق»); the current year's balance prorated to the effective date, plus one previous year's remaining (`Separation:Settlement:LeaveCarryOverYears=1`).
- **The tax on the settlement:** `TaxTreatment` in the rule, interim `Exempt`.
- **D-SEP-5, payment with an open clearance:** forbidden — the settlement is held until `ClearanceStatus=Closed`. No automatic deduction of a loss's value: an informational line until a charge decision with its legal basis (wave 2).
- **Death:** the settlement is calculated, `PayeeKind=Estate`, and held «بانتظار حصر الإرث»: its payment needs the heirs' data (wave 2).
- **The last month:** the «last days» component inside the settlement, not a separate `FinalSettlement` run; a posted run that covered days after the effective date gives a recovery line.
- **D-WF-1:** every act on money passes a second person on the server.
- **D-51-2:** the module's policies and their configurable roles.
- **D-S2S-4:** a check that cannot answer refuses.
- **D-QA-20:** the evidence of record is the PR run's artifact.

## Prompt-level decisions

| # | Decision |
|---|----------|
| P-1 | **Where and how.**<br>• Branch `feature/plan-64-sep-final-settlement` from `origin/main` (plan 0.1), in the main folder.<br>• **The first commits:**<br>&nbsp;&nbsp;– cherry-pick the merge note of `docs/plan-63-merge-note`. If the branch is gone, rebuild its record from GitHub (PR #66, its runs, its merge commit), and say so;<br>&nbsp;&nbsp;– commit this prompt file. If the owner pasted it into the session rather than saving it, write it from the session's text first, as PLAN-54..63 did;<br>&nbsp;&nbsp;– then delete `docs/plan-63-merge-note` once its content is on your branch (`git branch -D`, after checking).<br>• **Never commit another task's prompt or progress file,** and never touch `fix/candidate-notifications` or its files.<br>• **One plan at a time:** no locks and no second clone. |
| P-2 | **The machine (Linux): awake, the disk, the memory, Docker, the ports.**<br>• **Keep the machine awake for the session, changing no setting:** `systemd-inhibit --what=sleep:idle --who=plan64 --why="PLAN-64" sleep infinity`, detached. Record its PID in `artifacts/plan64/keepawake.pid`, and stop it **by that PID** at the end. If the machine restarts, start it again and record it.<br>• Bring every stack you start down with `down -v` when you are done with it.<br>• **Remove only this repository's leftovers:** compose projects `hrm-*`, Testcontainers, this plan's images and this repository's build cache (by id). Never prune, stop or remove another project's images, containers or volumes, or the owner's dev containers.<br>• **The disk:** read `df -h /` and `docker system df` before every image build and every stack start.<br>&nbsp;&nbsp;– Build an image only with at least 12 GB free. Below that, prune this repository's build cache and remove this plan's unused images first (PLAN-63 started at 11 GB);<br>&nbsp;&nbsp;– a watch that stops a build near 2 GB free stops it **by its PID**;<br>&nbsp;&nbsp;– if 12 GB cannot be reached without touching other projects: `BLOCKED:`, one line — the owner frees space.<br>• **The memory, before a stack start:**<br>&nbsp;&nbsp;– nothing heavy beside it: no build, no test host, no browser, no idle stack of this repository;<br>&nbsp;&nbsp;– read `uptime` and `free -m` first, and start only when the load is below the number of CPUs;<br>&nbsp;&nbsp;– a start that fails from the load (a health check timing out, a 401 during the identity sync, a segfault) is retried after the load falls, three times at most, each failure and its cause recorded;<br>&nbsp;&nbsp;– no unit or solution build while a stack is up.<br>• **The images:** one service at a time from the local base images (`acceptance-up.ps1 -UseLocalBaseImages`, and the helpers PLAN-53..63 kept outside the tree).<br>&nbsp;&nbsp;– This plan changes ServiceDefaults (a named S2S policy), MessageContracts, Payroll, HR.Contracts and HR.Core (two migrations in two services), and the tests;<br>&nbsp;&nbsp;– build every service image once from this tree, and **the migrator image** through `docker compose build`;<br>&nbsp;&nbsp;– then rebuild only the images a fix reaches. Never commit a helper.<br>• **One heavy job at a time:** never an image build beside a host test run or a browser check.<br>• **After an image build,** check that every service image and the migrator were rebuilt from this tree. A failed build leaves stale images, and a `-NoBuild` run on them proves nothing.<br>• **Before each stack start,** check the stack's host ports with `ss -ltn` and `docker ps`. A port held by something that is not this repository's: `BLOCKED:` with the port.<br>• **The local CI steps:** `scripts/ci/run-steps.sh --all` natively in a fresh clone of HEAD, with the compiler servers and node reuse off and `dotnet build-server shutdown` first (see «Where things stand»), naming each step not run and why. |
| P-3 | **The baseline (plan 0.2–0.4),** into `reports/plan64-baseline.md`.<br>• **0.2:** the build, and the plan's filter `EndOfService\|Eos\|PayrollEngine_CalculateEndOfService\|ContractSeparationChain\|Pay00\|Sep063` on the unit and integration projects, green or each failure recorded.<br>• **0.3, the dependencies and their adapter** (the plan's risk row: the names differ from what it assumed): PLAN-54's version per regime and its import, PLAN-58's issuer and `SettlePaymentBatchHandler`, PLAN-63's `DeactivatedBySeparationId` — each found and named, and the adapter this prompt sets recorded (the run-less batch, P-8; the service-record controller, P-4).<br>• **0.4, the data, on a fresh prod-like stack and on the demo (read-only):**<br>&nbsp;&nbsp;– settlements by status, with and without `SeparationRecordId` (none of them has an inputs snapshot: all become legacy, P-7);<br>&nbsp;&nbsp;– `AdvanceFinalRecovery` deductions by applied or not, and which of them a settlement of the same separation or employee covers;<br>&nbsp;&nbsp;– unapplied `AdvanceRecovery` and `CorrectionRecovery` deductions of employees in a terminal status;<br>&nbsp;&nbsp;– the framework versions per regime code: schema version, publication status, effective date, which governs today;<br>&nbsp;&nbsp;– `FinalSettlement` runs by status;<br>&nbsp;&nbsp;– Payroll's checksums (the demo moves money).<br>• **The readers of a batch's run and an order's run and line** (every one of the files that read `PayrollRunId`, `PayrollRun` or `SalaryLineId` on a batch or an order), each with what it does for a batch with no run (P-8).<br>• **The paths:** every test, helper and server check that creates, reads, approves or pays a settlement, reads `AdvanceFinalRecovery`, counts deductions, or reads the end-of-service fields. |
| P-4 | **The inputs (plan §1).**<br>• **HR.Core's service record:** `GET api/internal/employees/{id}/service-record` in its own controller (`EmployeeServiceRecordInternalController`), under a new named S2S policy (`HrCoreServiceRecordS2S`: scope `hr-core.lookup`, clients hr-contracts and payroll only), returning:<br>&nbsp;&nbsp;– `HireDate`; `FirstAppointmentDate` (the oldest employment record's start);<br>&nbsp;&nbsp;– `CurrentEpisodeStart` (after PLAN-63's rehire, the first record of the current episode; otherwise none);<br>&nbsp;&nbsp;– `Interruptions` (the gaps between employment records; empty for an unbroken service).<br>&nbsp;&nbsp;Its rows in `deploy/wiring/service-wiring.json` (the endpoint; hr-contracts' and payroll's `calls[]`), the policy inventory, `ProductionWiringMatrixTests`; a user's token → 403, another service's → 403 (`Sep064ServiceRecordEndpointTests`).<br>• **The service start:** `CurrentEpisodeStart` when there is one; otherwise the earlier of `HireDate` and `FirstAppointmentDate`; none → the party faults «لا تاريخ بدء خدمة للموظف». The years: the days from the start to the effective date minus the interruptions, counted by the calendar (whole years by anniversary, then the remaining days over that year's length), rounded by the version's rounding.<br>• **HR.Contracts' snapshot at the execution** (`ExecuteSeparationCommand`, in its one save):<br>&nbsp;&nbsp;– the service record read through HR.Core's client (D-S2S-4: no answer → the execution is refused with its reason, nothing changed);<br>&nbsp;&nbsp;– **`SeparationLeaveBalanceCalculator`** (`HR.Contracts.Application/Services/`): the current year's entitlement prorated to the effective date (`TotalEntitlement × elapsed days ÷ the year's days − Used`) plus the remaining of up to `LeaveCarryOverYears` previous years; its basis written in Arabic; it replaces `ComputeAnnualLeaveRemainingAsync`;<br>&nbsp;&nbsp;– saved on the record (`ServiceStartDate`, `LeaveDaysBalance` decimal, `LeaveBalanceBasis`, the service record's summary) by `<ts>_SEP064_SeparationServiceSnapshot`, and carried by `IStartSeparationSaga` and `IExecuteSeparationParty` (`ServiceStartDate`, `LeaveDaysBalance`, `LeaveBalanceBasis`, `=> null`; `SchemaVersion => 4`) through the saga's state.<br>• **Payroll's profile:** the active one, else the employee's latest (its reason in the inputs); none → the party faults «لا ملف أجر للموظف» — never `payroll:settled` without a settlement.<br>• **A message without a service snapshot** (a saga started before this release) → the party faults «رسالة فصل بلا لقطة خدمة — فصل سابق لـ PLAN-64»; nothing falls back to `RemainingLeaveDays` or the profile's date. |
| P-5 | **The rules (plan §2).**<br>• **`EosRule`** (`Payroll.Domain/Entities/EosRule.cs`), a child of a framework version:<br>&nbsp;&nbsp;– the key `(RegimeCode, SeparationTypeCode or "*")`, the regime being the service regime (Departures); a type's own rule wins over `*`;<br>&nbsp;&nbsp;– `GratuityMode` (`None`, `Tiered`), `Tiers` (years threshold, rate), `GratuityBase` (`BaseSalary`, `BasePlusFixedAllowances`), `LeavePayout`, `LeavePayoutMaxDays?`, `LeaveDailyDivisor`, `FinalPay`, `TaxTreatment` (`Exempt`, `Taxable`), `PayeeKind` (`Employee`, `Estate`), `LegalSourceId`, `Article?`, the legal status and its exception (`PayrollLegalValueStatus`, `InterimExceptionId`).<br>• **The packs:** `schema.v1.json` gains an optional `eosRules[]`; `law50-interim.json` gains the rules of `law50`, `special_banking` and `special_judiciary` (`*`: no gratuity; `Death`: `PayeeKind=Estate`); a new `law53-interim.json` (its fields from `PayrollRegimeSeed`'s law53 values; `law53` `*` tiered 0.5 up to 5 years and 1.0 after; `Death`: `Estate`). Every rule `Interim` with its exception.<br>&nbsp;&nbsp;– Law 53 has no exception today: add `EX-STR2-LAW53-UNCERTIFIED` to the register and to `docs/str-legal/control-catalog.json` as their own rules ask (the same expiry as its siblings; its basis the owner's acceptance of D-PAY-7 and D-SEP-2 on 2026-10-31; the signatures it needs listed for the owner); `scripts/str002-control-catalog-validate.ps1` green.<br>• **The import, the validation, the clone and the fingerprint:** `PayrollFrameworkPackValidator` (a rule's fields, its exception, one rule per key, tiers ascending), `PayrollFrameworkPackMapper`, `PayrollConfigurationVersioning`'s clone (`Pay054CloneCarriesEverythingTests`), `PayrollConfigurationHashService`: **a version that carries rules has `HashSchemaVersion` 3** — v2's content plus its rules in a fixed order; 1 and 2 stay as they are and are verified by their own schema. Every check that asks «legacy or current» (`IsLegacyFramework` and its readers) answers the same for a v2 version as before. The framework's writers list (`Pay054FrameworkWritersTests`) gains the rules' writers.<br>• **The legacy versions' interim rules:** `PayrollRegimeSeed` gives its law50 and law53 v1 versions the packs' rules; `<ts>_SEP064_SettlementGovernance` gives them to every existing v1 version of those codes (per tenant), `FORCE` lifted per table for the statement. A parity test: the seed's and the migration's rules equal the packs'. **A v2 version is never changed.**<br>• **The four old fields:** no C# default; no calculation reads them (a guard: their readers are the version's own content — the validator, the mapper, the field sources, the clone, the hash, the edit page); the version's page says the rules below decide.<br>• **The version that decides:** `ResolveGoverning(…, the effective date, the record's payroll regime)`; for a special regime, the governing `LAW_50_2004` version, named in the inputs. No version, or no rule for the regime and type → the party faults «لا قاعدة نهاية خدمة منشورة للنظام X/النوع Y» (rule 1).<br>• **The interim gate:** a settlement passes `PayrollInterimGate` as a run does; an expired exception faults the party with the gate's message. |
| P-6 | **The calculation and its lines (plan §2).**<br>• **`EndOfServiceCalculator`** (`Payroll.Domain/Services/EndOfService/EndOfServiceCalculator.cs`), a pure function: (the inputs' snapshot, the rule, the version) → lines, a net and a receivable. No default; a missing rule is an error; `decimal` only, the version's rounding (rules 1–3).<br>• **`EndOfServiceSettlementLine`:** the kind (`FinalPay`, `LeavePayout`, `Gratuity`, `OverpaymentRecovery`, `AdvanceRecovery`, `Tax`, `AssetLiabilityInfo`), the basis, the quantity, the rate, the amount, the Arabic explanation, `LegalSourceId`, the revision.<br>&nbsp;&nbsp;– **`FinalPay`:** by the version's proration from the start of the unpaid period (the day after the last posted regular period that paid him, or his profile's start) to the effective date, with the active fixed allowances; zero when a posted run covered it;<br>&nbsp;&nbsp;– **`LeavePayout`:** `min(the balance, LeavePayoutMaxDays)` × the daily rate (`LeaveDailyDivisor`); `null` cap → the badge;<br>&nbsp;&nbsp;– **`Gratuity`:** `None`, or the tiers on the service years and the rule's base;<br>&nbsp;&nbsp;– **`OverpaymentRecovery`** (negative), by **`OverpaymentDetector`** (`Payroll.Application/Services/EndOfService/`): the employee's **posted** regular lines whose period runs past the effective date — the period's gross × its working days after the effective date ÷ its working days (the version's non-working days and holidays); **and every free approved `CorrectionRecovery` deduction of the employee** (PLAN-56's readiness note), each its own line;<br>&nbsp;&nbsp;– **`AdvanceRecovery`** (negative): the employee's unapplied approved `AdvanceRecovery` installments, whatever their due date, in one line;<br>&nbsp;&nbsp;– **`Tax`** (negative): only when the rule says `Taxable`, by the version's own brackets through the engine's tax function; `Exempt` writes none and names the treatment in the inputs;<br>&nbsp;&nbsp;– **`AssetLiabilityInfo`:** amount 0, naming the clearance's open items it knows; never deducted (D-SEP-5).<br>• **The single ledger:** `DeductionRecord.SettledBySettlementId`; the installments and the correction recoveries a settlement takes are marked **in its own transaction**; `PayrollPartitionInputLoader` never loads a marked one (rule 4, after a rehire too); **no `AdvanceFinalRecovery` is created any more**.<br>• **`EmployeeReceivable`** (new): a negative net → a receivable for its amount, its reason and the settlement; the net payable 0. Recorded only: its collection is outside this plan.<br>• **The snapshot:** `InputsJson`, `InputsHash`, `FrameworkVersionId`, `EosRuleId`; the same inputs → the same hash and lines (a determinism test).<br>• **Removed:** `EndOfServiceCalculation`, `PayrollEngine.CalculateEndOfServiceReal`, `CalculateEndOfServiceCommand`; their tests move to the calculator (`Phase7_BusinessLogicDepthTests.cs`, `Phase2Tests.cs`).<br>• **A new run of type `FinalSettlement` is refused** at its creation, «التسوية النهائية تُحسب في صفحة التسوية، لا في تشغيل»; the existing ones stay. |
| P-7 | **The governance (plan §3).**<br>• **`EndOfServiceSettlement : AuditableEntity`** and `<ts>_SEP064_SettlementGovernance` (no byte order mark; the new tables with their tenant column and row security, `TenantRlsMigrationHelper.EnableRls`):<br>&nbsp;&nbsp;– `CreatedBy`, `CalculatedBy` (`null` = the system), `RecalculatedBy`, `RecalculatedAt`, `RecalculationReason`, `ApprovedBy`, `ApprovedAt`, `Revision`, `ClearanceStatus`, `PayeeKind`, `HoldReason`, `PaymentBatchId`, the snapshot of P-6; `xmin` as its concurrency token;<br>&nbsp;&nbsp;– the lines of every revision kept; the unique index on `SeparationRecordId` kept.<br>• **The state machine:** `Draft → Approved → PaymentRequested → Paid`; from any status before `Paid`, `OnHold` (the clearance, the estate) and back; `Cancelled` (PLAN-63's compensation, P-9). `OnHold` and `PaymentRequested` appended to `EosStatus` (text: the rollback note, P-17).<br>&nbsp;&nbsp;– **`OnHold` keeps the stage it holds** (`StatusBeforeHold`): an approval acts on that stage (a held draft becomes a held approved settlement), and the hold's end returns it to its stage. So the approver need not wait for the clearance, and nothing is paid before it closes.<br>• **`Create` removed** (GET and POST, and its view): a settlement is made by the separation's party only.<br>• **`RecalculateEndOfServiceCommand`** (`PayrollProcess`; a reason of 20 characters or more; `Draft` or `OnHold`): HR.Core's service record read again (Departures), Payroll's own inputs read again, the execution's leave balance kept; `Revision+1`, the previous lines kept.<br>• **`ApproveEosSettlementCommand`** (`PayrollApprove`): the approver from the claim, never from the request; different from `RecalculatedBy`, `CalculatedBy` and `CreatedBy` when they are people; a `Draft`, or an `OnHold` whose stage is `Draft`; a settlement of a cancelled separation, or a legacy one, refused; two concurrent approvals → one wins (`xmin`).<br>• **The page** (`Views/EndOfService/Details.cshtml`): the lines with their explanations and references, the badges (interim, «بانتظار التصديق»), the revisions, the hold's reason, the inputs' summary; the actions by status and role, each with its antiforgery token.<br>• **Legacy settlements** (every one without an inputs snapshot: the demo's seed, any typed one): marked «قديمة» by the migration; read-only; never approved, requested or paid; a recalculation is offered only when its separation has this release's snapshot (otherwise refused with its reason). |
| P-8 | **The payment and the hold (plan §4).**<br>• **`RequestEosPaymentCommand`** (`PayrollPost`): an `Approved` settlement, `ClearanceStatus=Closed`, `PayeeKind=Employee`, not held, a verified bank account in force; the requester never its approver. It makes the batch through the issuer, and the settlement `PaymentRequested`, in one save.<br>• **The settlement's batch has no run:**<br>&nbsp;&nbsp;– `PaymentBatchSource.FinalSettlement` (appended); `PaymentBatch.EndOfServiceSettlementId`; `PaymentOrder.EndOfServiceSettlementId`; the run of both, and the order's line, become optional;<br>&nbsp;&nbsp;– `PaymentBatchIssuer` gains its second entry (one order for the net, to the verified account), still the only maker; `Pay058SinglePaymentPathArchitectureTests` names `RequestEosPaymentHandler` as its second caller;<br>&nbsp;&nbsp;– **every reader from P0's inventory** handles such a batch, each with a test: the sum rule (`PaymentBatchLedger`: its orders not cancelled = the settlement's net), `process` and `submit-held` (`PaymentBatchSod` read for a settlement — the sender is neither its approver nor the person who recalculated it, as a run's sender is neither its creator nor an approver; the fraud scan of the one employee; the gate; the bank file and its rows), `ack`, the four-eyes settlement and rejection, the account pinning and repinning, the batch pages, the reports and exports;<br>&nbsp;&nbsp;– a run's batch behaves exactly as before (AC-PAY-58, AC-PAY-59 and the payment tests unchanged).<br>• **`Paid` only from the batch's settlement:** `SettlePaymentBatchHandler` sets the settlement `Paid` for a final-settlement batch; nothing else sets it. A rejected or returned batch takes the settlement back to `Approved` with the batch's reason. **`MarkPaid` removed** (its action, command and button).<br>• **`SeparationClearanceStatusConsumer`** (`Payroll.Infrastructure/Consumers/`), the first consumer of `ISeparationClearanceStatusChanged`:<br>&nbsp;&nbsp;– it keeps the latest status per separation by `ChangedAt` (an older event never overwrites a newer one), **whether or not the settlement exists yet**: a settlement made later starts from it;<br>&nbsp;&nbsp;– none heard, `NotStarted` or `Open` → held «بانتظار براءة الذمة» (fail-closed); `Closed` → the clearance's hold lifted (an estate's hold stays);<br>&nbsp;&nbsp;– idempotent by the message; its rows in the inventory and the matrix.<br>• **The estate:** `PayeeKind=Estate` → `OnHold` «بانتظار حصر الإرث»; its payment refused (wave 2). |
| P-9 | **What PLAN-63 left to this plan.**<br>• **The compensation** (`CompensateSeparationCommand`) learns the new statuses and markers:<br>&nbsp;&nbsp;– a `Draft` or `OnHold` settlement → `Cancelled`; its marked installments and correction recoveries released (`SettledBySettlementId` cleared, so they return to the ledger as they were); its receivable cancelled with the reason;<br>&nbsp;&nbsp;– `Approved`, `PaymentRequested` or `Paid` → it faults «تسوية معتمدة — يلزم عكس مالي» (unchanged): no money is moved;<br>&nbsp;&nbsp;– PLAN-63's handling of an older `AdvanceFinalRecovery` stays.<br>• **After a rehire:** the previous episode is untouched — its settlement, its lines, its marked installments — and the first run of the new episode applies none of them (AC-SEP-64h); the next settlement counts the current episode only (P-4).<br>• **Older `AdvanceFinalRecovery` deductions** (the plan's risk row): the migration marks one settled when a settlement of the same separation exists (by PLAN-63's `SourceReference`, or, for an older one, by the employee when exactly one settlement of his exists); the rest are listed by `sep064-legacy-settlements-report.ps1` for a person to review. P-3 counts both. |
| P-10 | **The leaver fixture; no new persona.**<br>• **`AcceptanceLeaverFixture`** learns new options, made on the products' own screens, by the people who own them:<br>&nbsp;&nbsp;– **a hire date** given on HR.Core's form (`CreateAsync`'s `HireDate`), and an employment history as far as HR.Core's screens give one;<br>&nbsp;&nbsp;– **an active contract and a priced pay profile** (as AC-SEP-63b's copy), so the profile's date is the contract's, not the hire's;<br>&nbsp;&nbsp;– **an approved advance** on HR.Contracts' advance path, whose installments Payroll makes (a large one for the debt copy);<br>&nbsp;&nbsp;– **a verified bank account** (payroll-processor registers, payroll-approver verifies, as AC-PAY-59's step 2);<br>&nbsp;&nbsp;– **an open custody item** (PLAN-62's `CustodyAsync`), and its return, for the clearance.<br>• **The copies:** `a-leaver` (law50) for a, c, d, e, f, g, h, i; `a-leaver-53` for b; `a-leaver-debt` is a law50 copy whose advance exceeds its entitlement. **`personas.json` stays at 73.**<br>• **The months** (P-11) are registered in `testdata/acceptance/payroll-months.json` under `AC-SEP-64`, for the stack the class runs on (that stack added to the registry's `stacks` with the seed's entries if it is a new one); `Pay059PayrollMonthsRegistryTests` and `pay059-validate.ps1` green. Each run the class leaves live is in its own months; every other run it cancels through PLAN-56's API in `finally`.<br>• **Named SQL allowances, each listed with its reason in `sep064-validate.ps1`:**<br>&nbsp;&nbsp;– AC-SEP-64g's rule: a reversible change of the key of the rule the copy would use in the governing legacy version, undone in `finally` (never a delete);<br>&nbsp;&nbsp;– any other only where no screen gives the state (a back-dated employment record, for instance), proved so by the reference check.<br>• **The templates are never changed;** the allowances live in the class, never in the shared fixture. |
| P-11 | **AC-SEP-64a..i** (`AcSep64FinalSettlementTests`; `[RequiredAcceptance]`; the eight evidence elements; a new copy per scenario; nothing left open; repeatable on one stack).<br>**The values asserted are computed in the test from the rule's published values and the scenario's inputs** (the plan: no legal number fixed in a test), and each scenario's calculation table goes into its evidence. The people are the products' own: `payroll-processor`, `payroll-approver`, `a-payroll-approver-2`, `a-payroll-poster`, `a-payroll-multirole`, `a-contracts-checker`, and PLAN-60's and PLAN-61's people for the separation.<br>• **a (law50, the last days):** a copy hired in 2006 (its profile from its recent contract), with an advance partly applied, resigned (with its notice exception, as PLAN-61's catalog asks) with an effective date in an unpaid month → service years from 2006 by the calendar (not the profile's date), no gratuity (the law50 rule), `FinalPay` for the unpaid days, `LeavePayout` by the balance and the cap, one `AdvanceRecovery` line for the unapplied installments only, each line with its reference, the inputs' hash kept; **no `AdvanceFinalRecovery` made**.<br>• **b (law53):** an `a-leaver-53` copy whose service starts in 2019 → its years from 2019, a gratuity by the law53 rule's tiers.<br>• **c (the debt):** the debt copy → an `EmployeeReceivable` for the difference, the net payable 0.<br>• **d (paid past the date):** a copy in a month of its own that a regular run of agency A **posted in full** with the copy in its scope (`PayrollCycleDriver`; the month by the registry), then separated with an effective date inside that month → an `OverpaymentRecovery` line for the working days after the effective date, and `FinalPay` 0.<br>• **e (payment):** `payroll-approver` approves; `a-payroll-poster` asks for the payment while the copy's custody is open → refused «بانتظار براءة الذمة»; the custody returned → the clearance `Closed` (Payroll's consumer) → the request accepted → a final-settlement batch with one order to the verified account → `process`, `ack`, the settlement by two people (PLAN-58's people) → the settlement `Paid`. **Negative:** `a-payroll-multirole` approves a second copy's settlement and then asks for its payment → refused.<br>• **f (no typing, no self-approval):** `POST ui/payroll/EndOfService/Create` with amounts → 404, and its GET → 404; `a-payroll-multirole` recalculates with a reason and then approves → refused; `MarkPaid` → 404.<br>• **g (no rule):** the copy's rule taken out of the governing version (the allowance) → Payroll's party `Faulted` «لا قاعدة نهاية خدمة منشورة للنظام law50/النوع …», an intervention, no settlement, no `payroll:settled`; cleanup: the rule put back, the intervention resumed → the settlement made → `Completed`.<br>• **h (rehire):** a copy settled with unapplied installments, rehired on PLAN-63's path → the first run of a month in which he is active (its month by the registry; calculated, then cancelled) applies none of the previous episode's installments, and lists none.<br>• **i (death):** a copy separated by `Death` with its certificate → a settlement with `PayeeKind=Estate`, `OnHold` «بانتظار حصر الإرث»; its payment request refused.<br>• **The class leaves** no payroll run live outside its months, no batch in flight but the posted batch of its own month (as AC-PAY-59 leaves its own), no rule changed, no version published, no intervention open. |
| P-12 | **What this plan changes for older tests and checks** (each adapted with its meaning kept; a test whose premise flipped changes, with its reason in the report).<br>• **The removed calculations' tests** (`PayrollEngine_CalculateEndOfServiceRealTests` and the end-of-service tests of `Phase2Tests.cs`) move to `EndOfServiceCalculator`, the values from a rule.<br>• **The separation's Payroll tests:** `ContractSeparationChain*`, the `Pay00*` tests that read a settlement, `PayrollFinancialInvariantsTests` (no `AdvanceFinalRecovery` made), `Sep063PayrollCompensateTests` (the new statuses and markers), and the saga's integration tests whose Payroll party now needs a service snapshot and a rule.<br>• **The framework's tests:** `Pay054HashV2Tests` (v3 beside v2), `Pay054CloneCarriesEverythingTests` (the rules), `Pay054FrameworkPackImporterTests` and `Pay054FrameworkGovernanceTests` (a pack with rules), `Pay054FrameworkWritersTests`, `Pay054EmptyDatabaseFirstRunPostgreSqlTests` (the seed with rules).<br>• **The payment path's tests** (`PaymentOrderServiceTests`, `Pay058*`, AC-PAY-58, AC-PAY-59): unchanged in meaning for a run's batch; the guard names the second caller.<br>• **The separation's acceptance classes** (AC-SEP-60..63, the journeys): an executed separation now produces a calculated settlement; any assertion on `payroll:settled` or on a settlement's amounts follows, its meaning kept.<br>• **The guards:** `PayrollWriteActionsTests`, `WriteActionsHaveExplicitPolicyTests`, `OrgScopeCoverageTests`, `GatewayApproverReachTests`, `InterfaceTextGuardTests`, `OutboxPublishOrderingArchitectureTests`, `Rel004CompatibilityTests` (the messages' v4), `ProductionWiringMatrixTests`, the TEN-002 tests (the new tables), `Pay059PayrollMonthsRegistryTests`.<br>• **The server checks:** a check that reads a settlement, the end-of-service page or `MarkPaid` (in `AcPay54VpsChecks.cs`, `AcPay58VpsChecks.cs` or another) reads the new state, its meaning kept. |
| P-13 | **CI placement and local testing.**<br>• **`tests/acceptance/ci-scope.json`:** `AcSep64FinalSettlementTests` in `prodLike[]`, `required: true`, as a group of its own, on the stack whose job stays under its limit by QA-066's rule once it is added (measured locally, then on the PR's first run); otherwise in a stage job of its own, with `ci.yml`'s matrix, `CiStepsParityTests` and `prodlike-final`'s wait following. Its months are on that stack's registry (P-10).<br>• `ac-ownership.json`: `AC-SEP-64` (PLAN-64, `provesClaim: true`, its reason).<br>• **The new PostgreSQL classes** carry `Category=Testcontainers`, so that CI's filter runs them.<br>• **Local testing** (the owner's rule of 2026-11-06): only what this plan touches; the full suite runs once in CI.<br>• **The plan's own filters** (its «Verification»), on the host: `Sep064\|EndOfServiceCalculator\|EosRule\|OverpaymentDetector\|SeparationLeaveBalance` on the unit project, `Sep064\|ContractSeparationChain\|Pay003\|Sep063` on the integration project (with `RUN_TESTCONTAINERS=true`), and `dotnet ef migrations has-pending-model-changes` for Payroll and HR.Contracts.<br>• **A fresh prod-like stack** (`scripts/acceptance-reset.ps1`, then `scripts/acceptance-up.ps1 -Profile ProdLike -UseLocalBaseImages -NoBuild`), under `RUN_ACCEPTANCE=true` and `ACCEPTANCE_REQUIRE_ALL=true`:<br>&nbsp;&nbsp;– the migrations' counts against P-3; the legacy report's output;<br>&nbsp;&nbsp;– the `journey` group first;<br>&nbsp;&nbsp;– `AcSep64FinalSettlementTests` alone, then **again alone on the same stack**;<br>&nbsp;&nbsp;– then the classes it shares a stack with in CI; then `main`; each class of `isolated` alone; `AcSep62AccessClearanceTests` and `AcSep63SagaCompensationTests` alone; the `s2s42` group with its overlays and recreated services;<br>&nbsp;&nbsp;– `scripts/acceptance-evidence-summarize.ps1`, then `down -v`.<br>• **The cycle stack:** `AcPay59FullCycleTests` (the payment path and the framework changed under it).<br>• **`leastpriv`** (two migrations): `AcOps38FirstBootTests` and `AcTen48LeastPrivilegeTests`.<br>• **The lab stack's `journey` and `main` groups,** and AC-24 and AC-25 there (the payment path).<br>• **E2E:** in CI only.<br>• **Then** the seeded counts of `scripts/acceptance-verify.ps1` by psql (`DATA-AUTH` 73, `DATA-DIRECTORY` 64, `DATA-SEPARATION` 86). Known local-only failures (`Ac42i` without `kubectl`) are recorded, not chased. |
| P-14 | **Scripts.**<br>• Every new or changed `.ps1` is ASCII-only, 5.1-compatible in syntax, and runs here with `pwsh -NoProfile -File …`.<br>• **`scripts/sep064-validate.ps1`** has a `-SelfTest` with planted defects, as `sep063-validate.ps1` does. It checks at least:<br>&nbsp;&nbsp;– the class required in its group, with `[RequiredAcceptance]`, and its months in the registry;<br>&nbsp;&nbsp;– no `EndOfServiceCalculation`, `CalculateEndOfServiceReal`, `CalculateEndOfServiceCommand`, `MarkEosSettlementPaidCommand` or `EndOfService/Create` left; no `new EndOfServiceSettlement` outside the separation's handler and the seeds;<br>&nbsp;&nbsp;– no numeric literal of the gratuity, the threshold or the divisor in the calculator; no reader of the four old fields outside the version's own content;<br>&nbsp;&nbsp;– no `AdvanceFinalRecovery` created; the loader excludes `SettledBySettlementId`;<br>&nbsp;&nbsp;– `Paid` set only by `SettlePaymentBatchHandler`; the issuer's two callers;<br>&nbsp;&nbsp;– every `Interim` rule of the packs cites an exception the catalog holds; the seed's and the migration's rules equal the packs';<br>&nbsp;&nbsp;– the two migrations exist without a byte order mark, and the one that changes data lifts and restores `FORCE`;<br>&nbsp;&nbsp;– no SQL write in `AcSep64*` but the named allowances (P-10).<br>• **`scripts/sep064-legacy-settlements-report.ps1`:** read-only; lists the legacy settlements (typed, or with no snapshot) and the older `AdvanceFinalRecovery` deductions (applied or not; marked by the migration or left for review), to a CSV under `artifacts/`; signs in with a session's cookie or a bearer token; unrolls its lists (tested with 0, 1 and 2 items). |
| P-15 | **The documents** (the plan's Deliverables).<br>• `docs/PAYROLL_CONFIG_VERSIONING.md`: the rules in the version, the packs' `eosRules[]`, `HashSchemaVersion` 3, the legacy versions' interim rules.<br>• `docs/FUN_002_JOURNEY_MATRIX.md`: `PayrollSettled` and its evidence (`eos:{id}`, or the party's fault).<br>• `docs/FUN_002_RECONCILIATION_CHECKLIST.md`: the settlement, its lines, the receivable, the hold, the payment by order.<br>• `docs/EVENT_PUBLISHER_INVENTORY.md` and `docs/MESSAGE_EVENT_MATRIX.md`: the messages' v4, `ISeparationClearanceStatusChanged`'s consumer.<br>• `docs/STR_002_CONFLICT_EXCEPTION_REGISTER.md` and the control catalog: the law 53 exception (P-5).<br>• **`docs/fun-separation/sep064-golden-cases.md`:** the golden cases' table from `Sep064CalculatorGoldenTests` (each case's inputs, rule, lines and net), with a column for the legal and payroll signatures — and the note that the rules are interim.<br>• `docs/OPS_VPS_SINGLE_HOST.md`: PLAN-64's section — the release, the migrations, the demo's checks and what they leave, the rollback note, the legacy report.<br>• **The «الحالة» lines** of G-SEP-08 and G-SEP-09 in the SEP study, and of G-PAY-14's end-of-service part in the PAY study. Each names the plan and its evidence (the folder `AC-SEP-64` of the PR run). |
| P-16 | **The demo server facts this plan must respect.**<br>• **It runs Production in demo mode** (`Deployment__Mode=demo`). The two migrations run there in P8; P0's picture says what their data steps will meet: the v1 versions that gain the interim rules, the seeded settlements that become legacy, the `AdvanceFinalRecovery` deductions marked or left.<br>• **The checks add no user.** They:<br>&nbsp;&nbsp;– read the release's state: the migrations, the readiness, each governing version and its rules;<br>&nbsp;&nbsp;– read the legacy settlements on the end-of-service pages («قديمة», no action but reading);<br>&nbsp;&nbsp;– prove `EndOfService/Create` and `MarkPaid` answer 404;<br>&nbsp;&nbsp;– run `sep064-legacy-settlements-report.ps1` (read-only): its list goes into the final report for the owner.<br>• **They never** execute a separation, approve, recalculate, request or pay a settlement, create a batch, import or publish a framework version, or change a rule there.<br>• **Nothing else moves:** Payroll's checksums (the demo moves money), the runs, the batches, the profiles, the separations by status — all as in the picture, except what the migrations' data steps change, counted before and after. |
| P-17 | **The demo server** (the GHCR path of `docs/OPS_VPS_SINGLE_HOST.md`).<br>• **When:** after the release branch is pushed (P7), with the running tag on `origin/main` (`git branch -r --contains 61d2711d4d20`).<br>• **Backup first:** `pg_dumpall` under `/opt/hrm/backups/pre-plan64-<utc>/` (700/600), verified as before (every `CREATE DATABASE` statement, `SHA256SUMS`).<br>• **Before the deploy, read-only:** P-16's picture, again if P0 took it.<br>• **The disk:** at least 15 GB free before the pull (49 GB after PLAN-63). Below that, remove unused images of the release tags older than the running one, as the OPS document's disk section says — never the running tag's images (your rollback), and never Seq's volume; record what you removed.<br>• **Build** in GitHub Actions: `gh workflow run deploy.yml --ref release/plan-64 -f action=build`, find its run (`gh run list --workflow deploy.yml --limit 1`), and wait in short polls (about 13 minutes; «Waiting»).<br>&nbsp;&nbsp;– It gives 17 images tagged with the first 12 characters of the branch's head, Trivy-clean and signed;<br>&nbsp;&nbsp;– a job red at Trivy has pushed an unsigned image: fix it and build again.<br>• **Deploy:** `scripts/vps/deploy.ps1 -Tag <sha12>`, and again at once if it stops at `keycloak-reconcile` after PostgreSQL. **Its bootstrap applies the two SEP064 migrations.**<br>• **Right after the deploy:** the readiness and the smoke; the migrations' data changes read and compared with P0's prediction.<br>• **The rollback:** `scripts/vps/deploy.ps1 -Rollback` brings back `61d2711d4d20` from GHCR. It is possible, and not advised: fix forward. `OPS_VPS_SINGLE_HOST.md` says so.<br>&nbsp;&nbsp;– The previous tag ignores the new columns and tables;<br>&nbsp;&nbsp;– it does not know `OnHold`, `PaymentRequested` or `PaymentBatchSource.FinalSettlement`: a settlement or a batch carrying one fails its pages there (EF refuses an unknown enum name);<br>&nbsp;&nbsp;– it reads the separation's messages of v4 as v3 (the new members ignored).<br>• **The demo stays usable** at the end of every turn. If a step fails and cannot be fixed in the turn:<br>&nbsp;&nbsp;– roll back to the previous tag, or fix forward;<br>&nbsp;&nbsp;– restore the backup only if data was damaged;<br>&nbsp;&nbsp;– prove the demo works, and record the downtime. |
| P-18 | **Merge, by you, only after green checks.**<br>1. Push the release branch **once**, in P7, after the local CI steps, the Release build and the pre-push check are green, in the same turn as the pre-push check (Lessons).<br>2. `gh pr create`, then wait («Waiting»), with the server phase (P8) beside it.<br>3. Only when every check is green: `gh pr merge <n> --merge`.<br>4. A red check: fix it on the release branch, run the unit suite and the format check, push that branch only, and wait again. A stage that failed plainly from the environment: `gh run rerun <id> --job <id>` the same day, and record it.<br>5. `main` is strict: if another PR merges first, merge `origin/main` into the release branch and wait for the rerun.<br>**The evidence of record is the PR run's artifact:** link it in the merge note, and commit no evidence. Never push to `main` directly, never force-push. |
| P-19 | **No regression of PLAN-25, PLAN-36..63, FIX-CAREERS-REF, DEMO-PAY, PLAN-66 and PLAN-67.** These stay green:<br>• **the payroll:** AC-PAY-54..56, AC-PAY-58, AC-PAY-59, AC-12, AC-21 (determinism: **every existing payroll result unchanged, unit for unit**), AC-22, AC-23, AC-24, AC-25, `AcLva57`, `AcIam53`;<br>• **the separations:** AC-SEP-60a..i, AC-SEP-61a..h, AC-SEP-62a..h, AC-SEP-63a..h (adapted as P-12 says);<br>• **the journeys:** the hire journey and its saga (`HireWizard`, AC-HCM-25a..h, `Hcm025PanelServerParityTests`, AC-HCM-29), the recruitment journeys and AC-HCM-30/31, the leave and advance requests, the contract lifecycle;<br>• **the approvals:** `Wf046CardApprovalTests`, `Wf046DisciplinaryApprovalTests`, AC-WF-46 with the orphan class, `AcWf43`, `AcWf44`, `AcWf45`, `AcPol47`, both `AcPol49` classes, both `AcTen48` classes;<br>• **the other classes:** `AcIam50`..`AcIam52`, AC-23, `AcUx67`, `AcS2s42`, `AcMsg40`, `AcInt37`, `AcOps38`, `AcOps39`, `AcQa41`;<br>• **the guards:** the architecture tests (`WriteActionsHaveExplicitPolicyTests`, `ModuleOverridesAreDeclaredTests`, `GatewayApproverReachTests`, `GatewayAuditorReachTests`, `OrgScopeCoverageTests`, `InterfaceTextGuardTests`, `GuardSelfTests`, `PayrollWriteActionsTests`, `PayProfileWritersTests`, `Pay054FrameworkWritersTests`, `Pay056NetComputationArchitectureTests`, `Pay058SinglePaymentPathArchitectureTests`, `TerminalStatusSourceTests`), `OutboxPublishOrderingArchitectureTests`, `Rel004CompatibilityTests`, `ProductionWiringMatrixTests`, `CiStepsParityTests`, `Pay059PayrollMonthsRegistryTests`;<br>• **the scripts:** the validate scripts `sep063`, `sep062`, `sep061`, `sep060`, `pay059`, `pay058`, `lva057`, `pay056`, `pay055`, `pay054`, `iam053`, `iam052`, `iam051`, `iam050`, `ux067`, `syr001` and `syr003`; `scripts/str002-control-catalog-validate.ps1`; `scripts/vps/lint-compose.ps1` (both chains); `scripts/int037-wiring-check.ps1`. `pol049-validate.ps1` and `acceptance-baseline-validate.ps1` are red on `main` already: record their state before and after. |

## Scope boundaries

**Out of scope** (from the plan):
- **PLAN-54:** the legal framework itself, its versions and the signed pack's import.
- **PLAN-58:** the single payment path, its orders, the treasury file and the gate.
- **PLAN-56:** the run's state machine, and recalculating an unposted run that includes a leaver (the risk row: the recovery here reads posted runs only; the reconciliation checklist records it).
- **PLAN-63:** the compensation of a draft settlement and the profile's restore at a cancel (extended here only for this plan's new statuses and markers, P-9).
- **Wave 2 (SEP-G, SYR-006):** the heirs' data, an estate's payment, the pension's referral (GOSI, GOIP).
- **Wave 2:** charging a loss's value to the employee by a decision (after D-SEP-5's legal decision); collecting a receivable.
- **Wave 2 (PAY-G):** the other movements' inputs of G-PAY-14 (promotion, secondment, a court's attachment).

**Never commit:**
- the owner's local edits (`global.json`, `tmp-vendors.html`) — check `git diff --cached --name-only` before every commit;
- `scripts/__pycache__/*`, `docs/thesis_diagrams/source/.$*`, or anything under `artifacts/`;
- another task's prompt or progress file, or a helper of the local image builds;
- test-rewritten `testdata/*/out/*.json`, or evidence from a local run;
- a screenshot or any other image;
- any secret, token, password or bank account number (templates keep their placeholders, `__SVC_SECRET__` or `${…}`), or a literal gitleaks would read as one.

**Never:**
- push to `main` or force-push, or rewrite a branch's history after it was pushed;
- merge with a pending or red check;
- touch the side PRs (#40, #42), Dependabot's PRs, the owner's branch `ops/ghcr-release-images`, its worktree, `fix/candidate-notifications`, or their branches;
- disable host-key checking;
- widen a policy, a scope or a role to make a page or a test work;
- let a settlement's amount come from a form, a request body or a constant in code;
- set `Paid` anywhere but in the batch's confirmed settlement; move money by a compensation, or reverse an approved, requested or paid settlement automatically;
- recover an installment twice, or let a later run apply one a settlement took;
- change a v1 or v2 version's fingerprint, or a published version's content beyond the interim rules a legacy v1 version gains (P-5);
- change an existing payroll result;
- write SQL to a settlement, a line, a deduction's marker, a batch or a version in a test — the migrations' tests plant their own data on their own database; this plan's acceptance code writes SQL only through its named allowances (P-10);
- add a row to any ceiling list: they only shrink (the writers of a pay profile stay six);
- on the demo: execute a separation; approve, recalculate, request or pay a settlement; create a batch; import or publish a framework version; change a rule; add a realm user; write a Keycloak user;
- stop or recreate the owner's dev containers; touch another project's Docker images, containers or volumes;
- print a password or a bank account number, or rotate a secret that exists on the server;
- weaken a guard, lower a coverage floor, delete a CI step, exclude a class, or mark a class not required to get green;
- leave a payroll run live outside the class's own months, a batch in flight or a rule changed at the end of a test; leave the demo server down at the end of a turn.

## Stop (record `BLOCKED:` and end the turn) if

- **A precondition fails** (port 22 at P0 excepted: Preconditions 4).
- **A data change of a migration cannot be proved as the migrator** under forced row security.
- **An existing payroll result would change** (AC-21, the engine's tests), and the cause cannot be removed without changing the plan's design.
- **A v1 or v2 fingerprint would change.**
- **AC-HCM-25's assertions, `Hcm025PanelServerParityTests`, or the meaning of AC-SEP-60..63, AC-PAY-58 or AC-PAY-59** would need to change.
- **No month of agency A is free** on the class's stack for AC-SEP-64d or h by the registry's rules.
- **12 GB free for an image build cannot be reached** without touching other projects, **or a port the tests read is held** by something else (P-2).
- **The server's free space is under 15 GB** before the pull, even after removing the older release images (P-17).
- **Port 22 is still blocked when P8 starts:** one line asking the owner to restore it.
- **A server deploy fails,** and neither the rollback nor the restore brings the demo back.

---

## P0 — Timing, keep-awake, preconditions, baseline

1. Write the `Started (UTC)` line (see «Timing»). Start the keep-awake process (P-2). Check the Preconditions.
2. `git switch -c feature/plan-64-sep-final-settlement origin/main`. Bring in PLAN-63's merge note, and commit this prompt file (P-1).
3. **The plan's baseline** into `reports/plan64-baseline.md` (P-3), and the demo's picture (P-16).
4. If port 22 is blocked, record it, and take the demo's readings at the start of P8.

Commit: `chore(sep064): baseline — the settlements by status and source, the advance recoveries, the framework versions per regime, the readers of a batch's run, the demo's picture`.

## P1 — The inputs and the rules (plan §1, §2; P-4, P-5)

- **HR.Core's service-record endpoint, its policy and wiring; HR.Contracts' snapshot at the execution, its calculator, its migration and the messages' v4; Payroll's choice of profile.**
- **`EosRule`; the packs, the schema, the validator, the mapper, the clone, the fingerprint v3; the law 53 exception; the legacy versions' interim rules; the four fields out of the calculation; the version that decides.**
- **Tests:**
  - `Sep064ServiceRecordEndpointTests` (the S2S scope; a user refused; another service refused);
  - `Sep064ServiceYearsTests` (leap years, the end of a month, an interruption, a rehired employee's current episode);
  - `Sep064LeaveBalanceTests` (the proration, the carry-over, the basis);
  - `Sep064EosRulePackTests` (a pack with rules imported, refused when a rule is malformed or cites no exception; the clone carries them; v3's fingerprint; a v2 version's answers unchanged);
  - `dotnet ef migrations has-pending-model-changes` clean for HR.Contracts and Payroll.

Commit: `feat(sep064): the settlement's inputs — HR.Core's service record, the execution's service snapshot and prorated leave balance; the end-of-service rules in the framework's version, its packs and fingerprint v3, and the legacy versions' interim rules`.

## P2 — The calculation and the ledger (plan §2; P-6)

- **`EndOfServiceCalculator` and its lines; `OverpaymentDetector`; the single ledger; `EmployeeReceivable`; the snapshot; the duplicates removed; the `FinalSettlement` run refused; the separation's handler on the calculator.**
- **Tests:**
  - `Sep064CalculatorGoldenTests` (the cases a–d and the death; the hash's determinism; no rule → an error) — the source of the golden table (P-15);
  - `Sep064OverpaymentTests`;
  - with `RUN_TESTCONTAINERS=true`: `Sep064SettlementPostgresTests` (the settlement and its marked installments in one transaction, a failure in the middle → nothing; the loader takes no marked installment; the unique index with revisions; the migration as the migrator);
  - the moved tests (P-12); `PayrollFinancialInvariantsTests`; the engine's tests unchanged.

Commit: `feat(sep064): one explainable calculation — lines with their basis and source, the last days, the leave payout, the tiered gratuity, the recovery of what was paid past the date, the advances once, the receivable; no hard-coded value and no second calculation`.

## P3 — The governance, the payment and PLAN-63's follow-ups (plan §3, §4; P-7, P-8, P-9)

- **The settlement's governance, its state machine, its page; `Create` and `MarkPaid` removed; `RecalculateEndOfServiceCommand`, `ApproveEosSettlementCommand`, `RequestEosPaymentCommand`; the run-less batch on PLAN-58's path; `SeparationClearanceStatusConsumer`; the estate's hold; the compensation's new statuses; the older `AdvanceFinalRecovery` deductions.**
- **Tests:**
  - `Sep064SettlementStateTests` (every move; the separation of duties at each act; a cancelled separation's approval refused);
  - with `RUN_TESTCONTAINERS=true`: two concurrent approvals (`xmin`) → one wins; the clearance's events out of order and before the settlement;
  - `Sep064PaymentPathTests` (a final-settlement batch through `process`, `ack`, the four-eyes settlement and a rejection; the sum rule; the bank file's row; a run's batch unchanged);
  - `Sep063PayrollCompensateTests` adapted; `Pay058SinglePaymentPathArchitectureTests`, `PayrollWriteActionsTests`, `WriteActionsHaveExplicitPolicyTests`, `OrgScopeCoverageTests`, `GatewayApproverReachTests`, `OutboxPublishOrderingArchitectureTests`, the TEN-002 tests.

Commit: `feat(sep064): the settlement's governance — no typed amounts, recalculation and approval by different people, payment only by an order on the single path, held until the clearance closes or the estate is known`.

## P4 — Acceptance, the older classes, CI, the scripts (P-10..P-14)

1. **The fixture's options** and **`AcSep64FinalSettlementTests`**, with its months in the registry.
2. **The older classes** P-12 names.
3. **CI scope:** the class in its group, `ac-ownership.json`, the job's first limit from the local measurement (P5).
4. **`scripts/sep064-validate.ps1`** with its `-SelfTest`, and **`scripts/sep064-legacy-settlements-report.ps1`**.
5. **The reference check** (one read-only subagent): the class's paths, fields, texts, months and personas against the source, before the first stack (Lessons).

Commit: `test(sep064): AC-SEP-64a..i on copies of the leaver templates, with their months in the registry; the older classes on the calculated settlement; CI placement; sep064-validate and the legacy settlements report`.

## P5 — Acceptance on the local stacks, then the independent review (P-13)

1. **Images and stacks.** Check the disk and the memory (P-2). Build the images, one service at a time, and the migrator. Record each stack's time to ready, and the migrations' run.
2. **The prod-like stack:** P-13's order. Record each scenario's people, ids, months, runs and batches, and the calculation table.
3. **The cycle stack, leastpriv,** and the lab stack's groups.
4. `scripts/sep064-validate.ps1` (and `-SelfTest`), `scripts/sep063-validate.ps1`, `scripts/pay059-validate.ps1` and `scripts/pay058-validate.ps1` (and theirs), the seeded counts by psql, `down -v`, and the committed evidence restored.
5. **The full Testcontainers step on the host,** with CI's filter.
6. **Independent review** (one fresh subagent), before the push, so that the server's images carry its fixes. It reads this prompt, the plan and the diff, and hunts for:
   - **the money:**
     - an amount that comes from a form, a request or a constant;
     - an installment or a correction recovery taken twice, or left for a later run after a settlement took it;
     - a net cut to zero instead of a receivable;
     - a `double`, or a rounding that is not the version's;
     - a calculation that is not deterministic;
     - an existing payroll result changed;
   - **the rules:** a rule found by today's version rather than the effective date's; a silent fallback; a missing rule that does not fault; a v1 or v2 fingerprint changed; a v2 version that became legacy; an interim rule with no exception;
   - **the inputs:** a service start from the profile; a previous episode counted again; a leave balance that changes after the execution;
   - **the governance:**
     - the approver equal to whoever calculated or recalculated it;
     - the requester equal to the approver;
     - `Paid` set by anything but the batch's settlement;
     - a held or an estate's settlement paid;
     - an act on a legacy settlement;
   - **the payment path:** a run's batch that behaves differently; a run-less batch a reader breaks on; the sum rule; the gate or the fraud scan skipped for a settlement's batch;
   - **the events:** a clearance event lost, applied out of order, or before the settlement exists;
   - **the compensation:** a released installment not given back, a receivable left, money moved;
   - **who may act:** a new action without its explicit policy, stance or antiforgery check; an S2S endpoint a user or another service reaches;
   - **the migrations:** a data change that matches nothing as the migrator; `FORCE` left lifted; something the previous tag cannot run beside (P-17);
   - **the tests:** one changed to pass rather than to keep its meaning; a SQL write beyond the named allowances; a run left live outside the class's months;
   - a deviation that defers part of the plan, or a part skipped or listed to save time.

   Use a refuter only for high findings. Fix what survives, with tests, and rerun only the classes the fixes touch.

Commit: `test(sep064): AC-SEP-64a..i pass on the prod-like stack, twice, with the other groups after them; review fixes`.

## P6 — The documents, `main` (P-15)

1. **The documents** P-15 lists, the golden cases' table, and the final report's draft up to the server's section, so that the local gates run on the documents too.
2. **`main`:** if `origin/main` moved (CANDIDATE-NOTIFY may have merged), merge it (never rebase), keeping both sides in the shared list files (`ci-scope.json`, the compose chains, the bundle list, the inventory, the months registry).
   - If another task added migrations to one of this plan's DbContexts, rebuild and recheck the models.
   - Rerun the unit, architecture and integration tests and the acceptance classes the merge touched. Record what the merged change means for P8.

Commit: `docs(sep064): the end-of-service rules in the framework, the settlement's lines, receivable, hold and payment by order, the golden cases for signature; G-SEP-08, G-SEP-09 and G-PAY-14's status` (and, only if the merge needed fixes, `fix(sep064): main merged, conflicts resolved`).

## P7 — Local gates, the release branch, the PR (P-18)

1. **Local gates, before any push:**
   - the full Testcontainers step on the host, with CI's filter (P5's, if nothing it builds or tests changed since; otherwise again);
   - `dotnet build HRManagement.slnx -c Release -warnaserror` (Lessons);
   - the local CI steps (P-2) on HEAD;
   - then `pwsh -NoProfile -File scripts/plan035-prepush.ps1`.

   All must be green, with every step not run named.
2. **In the same turn as the pre-push check:**
   1. Merge the feature branch into a new `release/plan-64` from `main` (`--no-ff`).
   2. Write `reports/plan64-pr.md` (short), and commit it before the pre-push check compares HEAD (Lessons).
   3. `git push -u origin release/plan-64`
   4. `gh pr create --base main --head release/plan-64 --title "PLAN-64: the final settlement — explainable, approved by another, paid by order" --body-file reports/plan64-pr.md`
3. **Start waiting** for the checks («Waiting»), and begin P8 beside them: alternate short waits on the PR's checks and on the server's work. A red check is read and fixed at once (P-18).

## P8 — The demo server (P-16, P-17), beside the PR's checks

Record every server change and its undo command **as you make it**.

1. Check SSH and P-17's condition.
2. Take the backup, then **verify** it. Take the read-only picture (P-16) again — Payroll's checksums included — and compare it with P0's.
3. **The disk, then the GHCR build of `release/plan-64`, then the deploy** (P-17). Record the build's run id and duration, the deploy's stretches (the bootstrap's migrations apart), the downtime, and the time to all healthy.
4. **Then check**, with evidence in `artifacts/plan64/vps/` (summarised in the final report, never in `acceptance-evidence/`). Run the server suites with nothing heavy beside them. The new checks go in a file `AcSep64VpsChecks.cs` (the partial class `AcOps36VpsBootTests`, tests `AC_SEP_64_vps_…`), and leave nothing open.
   1. **The release:** the running tag, everything healthy, the two SEP064 migrations in their databases' history, none pending.
   2. **The migrations' data:** the v1 versions that gained the interim rules, the settlements marked legacy, the `AdvanceFinalRecovery` deductions marked or left — each against P0's prediction; `FORCE` back on.
   3. **The rules:** each governing version per regime, and the rule each regime and type would use.
   4. **The pages:** the legacy settlements read («قديمة», no action); `EndOfService/Create` and `MarkPaid` → 404.
   5. **The legacy report** (read-only), its list for the owner.
   6. **Nothing else moved:** the pictures as in step 2, but for what step 2 of this list counted.
   7. **Everyone else is unchanged:**
      - the 100 older server checks pass, class by class, with the browser tours one at a time (Lessons);
      - CANDIDATE-NOTIFY's checks too, if it merged;
      - `scripts/vps/smoke.ps1 -RequireIntegrationWiring` is green; `AcOps36VpsBootTests` (36j excepted) and `AcInt37VpsServerTests` pass;
      - the checks that flicker from this machine are rerun alone.
5. **If anything fails and cannot be fixed in the turn:** roll back or fix forward as P-17 says, prove the demo works, and record it.

Commit (pushed to the release branch): `test(sep064): the demo server on this release — the migrations, the interim rules of its versions, the legacy settlements, no typed settlement and no manual payment; PLAN-36..63 server checks still green`.

## P9 — The final report, the merge (by you), the merge note

1. **`reports/plan64-final-report.md`** (English), with these sections:
   1. Summary per phase.
   2. Commits.
   3. **Decisions applied and deviations:** each item of «Where this prompt departs», with its outcome, and anything else. No deviation defers part of the plan.
   4. **The inputs:** the service record, the service start and years, the leave balance, the profile, the snapshot.
   5. **The rules:** the entity, the packs, the fingerprint v3, the legacy versions' interim rules, the law 53 exception, the version that decides.
   6. **The calculation:** each line's rule, the ledger, the receivable, the determinism.
   7. **The governance:** the fields, the state machine, the separation of duties, the legacy settlements.
   8. **The payment:** the request, the run-less batch and each reader adapted, `Paid`, the clearance's consumer, the estate.
   9. **PLAN-63's follow-ups:** the compensation, the rehire, the older deductions.
   10. **AC-SEP-64a..i:** each scenario with its people, its months, its runs and batches, its calculation table, and what it proved; both runs on one stack; the other groups after it.
   11. The existing tests and checks that changed, each with the meaning it keeps.
   12. The guards and their own negative tests.
   13. Unit, architecture, integration and acceptance results; the PR run's artifact link as the evidence of record.
   14. **The server:** before and after, changes and their undo, the backup location, the migrations' result, the rollback note.
   15. **Changes for operators and API clients:**
       - the settlement's page and actions, their policies;
       - `Create` and `MarkPaid` gone; the payment request; the batch's new source;
       - the new statuses; the receivable;
       - the S2S endpoint; the messages' v4.
   16. **For the owner:** the legacy report's list on the demo; the golden cases' table for the legal and payroll signatures; the law 53 exception's signatures; the interim rules' expiry with STR-002's.
   17. Items that other plans own (Scope boundaries), and defects for later plans.
   18. **Timing:**
       - total wall-clock;
       - active time, waiting for CI, and every stop with its cause;
       - the build, migration, acceptance and deploy times; each run of AC-SEP-64, and each payroll run in it;
       - Actions minutes;
       - the output of `pwsh -NoProfile -File scripts/plan-timing.ps1 -From 25 -To 67`.
   19. **A readiness note:**
       - **PLAN-65:** the rerun of wave 1 sees a calculated settlement at every separation, its lines and its hold;
       - **wave 2:** the estate's payment, the charge of a loss, a receivable's collection, the signed rules;
       - the fixture's new options, the months the class holds, and `AcSep64`'s place in CI.

   Commit it on the release branch with the documents' last changes. A commit that leaves the code tree unchanged reuses the PR's green run.
2. **The merge (P-18), when every check is green:** `gh pr merge <n> --merge`.
3. **Then:**
   - `git switch main; git pull --ff-only`, and verify that `main` = `origin/main`;
   - record the PR link, each check result, the merge commit and the post-merge run in `reports/plan64-progress.md`, stamped `Merged by agent on owner instruction (UTC): <timestamp>`;
   - commit that note on a local branch `docs/plan-64-merge-note`, as the plans before did, so the next plan brings it in. **Do not open a second PR for it;**
   - stop the keep-awake process by its PID (P-2).

## Definition of done

- **No path in the code makes a settlement from typed amounts, holds a fallback value of an end-of-service rule, or sets `Paid` but the confirmed settlement of its payment order.**
- **One calculation** of the settlement (`CalculateEndOfServiceReal`, `CalculateEndOfServiceCommand` and `EndOfServiceCalculation` removed).
- **Every settlement has explained lines,** its inputs' fingerprint, its rule and its framework version; the same inputs give the same lines.
- **No installment is recovered twice,** and none a settlement took reaches a later run, after a rehire too.
- **Every existing payroll result is unchanged,** and no v1 or v2 fingerprint changed.
- **AC-SEP-64a..i = Pass** under `ACCEPTANCE_REQUIRE_ALL=true`:
  - locally twice on one stack, each run alone, with the other groups passing after them;
  - on the PR run, required, its folder `AC-SEP-64` with the eight elements and the calculation table of each scenario.
- **The golden cases' table** (`docs/fun-separation/sep064-golden-cases.md`) is ready for the legal and payroll signatures.
- **The two migrations are proved as the migrator** (leastpriv), and the one that changes data lifts and restores `FORCE`.
- **The «الحالة» lines** of G-SEP-08, G-SEP-09 and G-PAY-14's end-of-service part name the plan and its evidence.
- **The older classes keep their meaning** (P-19).
- **Nothing in the plan was deferred to save time;** the deviations are those of «Where this prompt departs», each with its reason.
- **The server** runs this code. Its migrations changed what P0 predicted and nothing else, no settlement can be typed or marked paid there, and the legacy report is with the owner.
- **The merge** is done by you, through a PR, after green checks.

Then reply with a short summary in Arabic:
- how a settlement is calculated now: from which date, by which rule, and its lines;
- what happens to an advance: recovered once, and never again after a rehire;
- what happens when the debt exceeds the entitlement, and when no rule exists;
- who calculates, who approves, who pays, and how a settlement becomes «مدفوعة»;
- the hold: the clearance and the estate;
- the demo: what the migrations changed there, and the legacy report's list;
- AC-SEP-64's result;
- the deviations in plain words (the service regime's rule, the specials, the legacy versions' rules, the run-less batch, the copy instead of a persona, the named allowance, the golden table's place, the demo's limits);
- what the owner has to sign: the golden table and the law 53 exception;
- how long the plan took, how long it waited for CI, and every stop with its cause;
- the PR link;
- the path of the final report.
