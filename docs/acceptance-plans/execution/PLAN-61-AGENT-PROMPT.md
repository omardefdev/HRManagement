# Task: PLAN-61 — One catalog of separation types per regime, and one entry to ending a service (SEP-B)

The deliverables:
- **A separation's type is checked when the record is created,** against a catalog of types for the employee's service regime:
  - each regime lists its types, and each type carries its notice, its evidence, its approval path, its legal source and its legal status; `death` is one of them;
  - a type the regime does not allow is refused before any record or transaction exists;
  - a notice shorter than the type's needs a reason and takes the sensitive chain;
  - each type's evidence is required at submission;
  - the check runs again at submission and at execution, and refuses when HR.Core cannot answer.
- **Only the separation journey ends a service in HR.Core.** No edit, correction, medical event or other path sets `Terminated`, `Retired`, `Resigned` or `Deceased`; only `SeparationCompletedConsumer` does.
- **Every inbound source opens one `Draft`,** which goes through PLAN-60's approval: a dismissal approved in Compliance, a medical committee's retirement, a resignation from another system. Each opens its Draft once, with its source and its reference.
- **G-ER-02 and G-ER-03 are contained:**
  - Payroll no longer deactivates a pay profile on a disciplinary action. It lists the profiles it deactivated before, and the approver restores them case by case;
  - closing a legal case publishes nothing, and no request without a valid employee creates a record.
- **AC-SEP-61a..h pass** on the production-like profile, required in CI.
- **The demo server** runs it.

It runs in one session with no owner action: the owner asked the agent to merge, so you merge after green checks.

## How to run this task — read before anything else

This is a **single prompt for one session**. Run it as phases **P0–P9** in order. **There are no owner actions in this plan**: every decision is taken (see «Decisions»).

**Why this plan exists:**
- **The types are not governed** (G-SEP-02's legal part, `docs/FUN_002_SEPARATION_GAP_STUDY.md`):
  - the pack lets `law50` use three types (`resignation`, `retirement`, `termination`). No regime allows `medical`, `disciplinary` or `judicial`, though the enum has them, and there is no `death`;
  - `notice_days` is loaded and never used;
  - the type is checked only at execution, after the approval and the decision.
- **Many paths end a service** (G-SEP-10):
  - the employee's edit page and an approved correction set any terminal status directly;
  - HR.Core's medical consumers set `Retired` at once, from a committee's decision or from a single doctor's recommendation;
  - `IEmployeeStatusChanged`'s only consumer is Auth.Directory, so the pay and the position carry on.
- **Discipline acts on pay outside the journey** (G-ER-02, `docs/HCM_006_EMPLOYEE_RELATIONS_GAP_STUDY.md`): an approved `Dismissal` deactivates the pay profile at once. The separation that follows finds no active profile and settles nothing.
- **A case's close separates nobody, judicially** (G-ER-03): `Close` publishes `ILegalJudgmentIssued` with an empty employee for every case.
- **PLAN-60 built the record's state machine, its one creation path (`SeparationRecordFactory`) and its approval.** This plan checks the type in that path and sends every source through it. PLAN-62..65 build on both.

**One plan at a time** (owner, 2026-11-07): this session works alone, in the main folder. There is no second clone and there are no locks.
- **The main folder** is `/home/omar/HRManagement` on the owner's Linux notebook, where PLAN-53..60 and FIX-CAREERS-REF ran. If the owner opened this session elsewhere, that folder is the main folder: record it. A folder's path is never a reason to stop.
- **PLAN-60 and FIX-CAREERS-REF are merged** (Preconditions).
- **Two side tasks, DEMO-PAY and CANDIDATE-NOTIFY, may or may not have run before this plan:**
  - if one is running, `BLOCKED:`;
  - if one merged, keep what it set up (its final report says what: DEMO-PAY's demo users and months, CANDIDATE-NOTIFY's overlay and relay), and its server check joins the older ones (P9).

**Complete execution** (owner, 2026-11-12, standing since PLAN-51): the owner wants every plan carried out in full, however long it takes.
- Time is never a reason to skip, defer or allowlist anything.
- Only what the plan itself assigns elsewhere stays out: its «Out of scope».
- Where the plan speaks in general, this prompt makes it concrete, and all of it is in scope:
  - **the catalog** (§1, P-4):
    - v2, with v1's fallback;
    - `death`, and the plan's six rules;
    - the three checks (creation, submission, execution);
    - the routing, the types endpoint and the screens;
  - **the record's source and evidence, and the two migrations** (P-5);
  - **the single entry** (§2, P-6): the status source on every call, the edit, the correction, the legal lifecycle, the medical consumers, and the architecture test;
  - **discipline** (§3, P-7, P-8): Payroll's deactivation gone, the dismissal's Draft, the finality confirmation, the report, the restore and its script;
  - **the judgment** (§4, P-7, P-9): the close's guard, no publication, the inbound refusals and their counter, the cleanup of empty records;
  - **the medical decision and the resignation** (§5, P-7);
  - **the tests:**
    - the plan's four unit classes and its PostgreSQL class;
    - `PayrollDisciplinaryNoDeactivationTests`;
    - the migrations' own test and the rollback reading (P-5);
  - **AC-SEP-61a..h** (P-11), required, with two new personas and the fixture's law53 copies;
  - **the scripts** `sep061-validate.ps1` (with `-SelfTest`) and `sep061-disciplinary-profiles.ps1` (P-14);
  - **the documents** of the plan's Deliverables, and the «الحالة» lines of G-SEP-02, G-SEP-10, G-ER-02 and G-ER-03 (P-15);
  - **what this plan changes for older tests and server checks** (P-12), each with its meaning kept;
  - **from its first commit:** every new action names its policy and its org-scope stance, and every new or changed write validates an antiforgery token.

**Where this prompt departs from the plan's text** (each with its reason in the decisions, and in the final report):
- **Inbound refusals** (P-7):
  - the permanent ones (no employee, an unknown one, one whose service ended) are logged and counted, with no retry, as the plan says;
  - the ones a person can fix or that may pass (HR.Core silent, a legal hold, no classified regime, a type the regime refuses) keep throwing, as PLAN-60 made them. A dismissal or a judgment must never be lost.
- **The empty-employee cleanup** (P-5): PLAN-60's backfill already cancelled those records, and its factory refuses new ones. `SEP061_CancelEmptyEmployeeSeparations` stays as the plan names it, a safety net proved by its migration test; it should match nothing on the stacks and on the demo.
- **AC-SEP-61h's first half** (the migration cancels planted records) is proved by `Sep061MigrationPostgreSqlTests`: a stack migrates before any test can plant. The scenario keeps the report and the restore, on a legacy deactivation re-created by a named SQL allowance of the class, because the code that made such a profile is gone (P-11).
- **Two new personas, not one** (P-10): `a-leaver-53`, and `a-disciplined`. The dismissal's subject needs an active, priced pay profile. A copy's profile is an inactive placeholder, on which the old code deactivated nothing either, so it would prove nothing.
- **The law53 copies have no contract,** and their regime is set by a second named SQL allowance of the fixture (P-10). Only law50 test contract types are seeded, and no screen classifies a new employee's regime. Scenario b needs the creation alone.
- **The report and the restore get a payroll controller of their own** (`api/payroll/disciplinary-deactivations`, P-8). `PayrollAdminController` is administrators-only by PLAN-55's design, and the restore is the approver's act.
- **A single medical recommendation changes no status at all** (P-6). The plan's §2 row keeps `FitnessForDuty` → `Active`, but its own §5 row for `IMedicalRecommendationIssued`, and D-TBH-1 as the owner accepted it, say a single recommendation «لا يفتح فصلاً ولا يغيّر حالة الموظف». This prompt follows D-TBH-1, so `FitnessForDuty` → `Active` goes too. The committee's `RETURN_TO_WORK` → `Active` stays, as the plan says.
- **The architecture test also covers direct writes of `CurrentStatus`** (P-6), not only the callers of `TryChangeStatus`.
- **An inbound reference that meets an open record** goes into a new append-only column, `LaterSourceReferences` (P-5, P-7): the record has no notes field.
- **An inbound Draft skips the notice check at creation,** and HR meets it at submission. Its source reference is its evidence (P-7).
- **The special regimes' types carry `legal_source_id: null`** (P-4): their laws are not in `legislation-register.json`. Their status is `ApprovedInterim` (D-SEP-1), shown «المرجع: بانتظار التصديق».
- **AC-SEP-61e's «appears in a calculation run»** is a run of a month of the class's own (a window in the months registry), cancelled through the API after the check (P-11).
- **PLAN-60's executing scenarios move from `Resignation` to `Termination`** (P-12): a resignation effective today now needs a notice exception, which would change their chain. The type is not their point.
- **The demo** gets refusal checks, the catalog read, one Resignation drafted and cancelled, and the deactivations listed (P-16). No disciplinary action, legal case or medical decision is created there, and nothing is restored.
- **The work is pushed and merged by you.** The plan's DoD says «local commits only; PLAN-35 is the owner's». The owner's standing instruction since PLAN-38 replaces that (P-18).

**Standing owner instruction on merges** (PLAN-38 to PLAN-60, FIX-CAREERS-REF, PLAN-66 and PLAN-67): **you** push the release branch, open the PR, wait for the checks, and merge — but **only when every check is green** (P-18).
- **Never ask the owner whether to merge:** his instruction is the permission. Asking cost PLAN-51 2 h 09 min.

If something truly needs the owner (a Stop condition), write `BLOCKED:` and end the turn.

**At the end of every phase:**
1. Build: `dotnet build HRManagement.slnx -warnaserror`, 0 errors.
2. Run the phase's tests.
3. Check formatting on the files you changed (see «Lessons»).
4. Commit, using the phase's commit message.
5. Update **`reports/plan61-progress.md`** — your checkpoint. It contains:
   - phase status;
   - decisions (with reasons);
   - files changed;
   - test results;
   - server changes and their undo commands;
   - open issues;
   - the exact next step.

**If you are resuming:** at start, or after any context compaction or restart, read `reports/plan61-progress.md` and `git log --oneline -20` **first**. Continue from the recorded next step. Never redo a committed phase. Before any remote or server step, check `origin/main` and the server's running tag.

**Timing (mandatory, the owner compares plans):**
- The **very first action** of the session is to create `reports/plan61-progress.md`. Its first line is:
  `Started (UTC): <timestamp>`
  where the timestamp comes from `date -u +%Y-%m-%dT%H:%M:%SZ`.
- Every phase records `Finished (UTC):`.
- Every resume records `Resumed (UTC):` with the reason.
- Record the duration of:
  - the inventories, the image builds (the migrator's apart), the stack starts and the migrations' first run;
  - each acceptance run (each AC-SEP-61 run apart, the second run on the same stack included);
  - the GHCR build and the deploy, and every GitHub Actions run.
- Record the time spent waiting for CI, and **any time the session stood still** (a stopped turn, the usage limit, the machine asleep or restarted, a full disk, a blocked port, GitHub), each with its cause.
- Never edit an earlier stamp.

**Economy mode** (the owner runs this session in Claude Code at `xhigh`). Economy is about tokens, never about doing less of the plan:
- Use **at most two subagents at a time**. Good uses: the P0 inventories, read-only; root-causing separate failures.
- Run **one independent review**, before the push and the server phase, so that the server's images carry its fixes. Use a refuter only for findings rated high.
- If the owner switches the session's multi-agent mode on, use it for one read-only verification of the review's fixes, two agents at a time.
- Write long outputs (inventories, logs, trx files) under `artifacts/plan61/`. Read only the failing parts.
- Do not re-read large documents you have already read in this session; take notes in the progress file instead.
- Build the acceptance images once per code state. Run the unit and integration filters before a stack run, and rerun only the classes that failed.

**Long commands.** A foreground command that outlives the tool's time limit ends the turn. So:
- Run anything that can outlive the limit in the background or detached, with its log under `artifacts/plan61/`, and poll it. That covers the unit suite, the Testcontainers step, an image build, a stack start, each acceptance run, the local CI steps, the GHCR build and the server suites.
- **Keep every wait short: poll a background job with calls of about five minutes at most, never one call near the tool's limit.** PLAN-55 and PLAN-56 stopped three times during one long wait on a job, each stop ended only by the owner's «Try again». PLAN-57..60 polled in short calls.
- **A wait that returns is not the end of anything: the very next action is another wait or check, in the same turn.** A turn ends only with the final reply, `BLOCKED:` or `WAITING-CI:`.
- Run **one heavy job at a time**: never an image build beside a host test run or a browser check (P-2).
- Stop a process **by its id**, never by a pattern: PLAN-53's watch loop killed its own shell with a pattern that matched itself, and PLAN-59's `pgrep -f` matched its own shell once.
- **Keep the progress file's next step exact before every long wait.** FIX-CAREERS-REF's process ended in the middle of a wait on its server chain, and the machine then rebooted: it stood still about four days, and resumed from its record.

**Waiting — for CI and for your own work.**
- **Never end the turn to wait** for CI or for work you started (a review, a build, a stack, a long check). Wait for it in the turn, as PLAN-49, PLAN-50 and PLAN-57..60 did.
- **For CI:** run `gh pr checks <n> --watch --interval 60` in the foreground with a time limit of about five minutes. When it returns because of the limit, run it again, until every check has finished. A call that returns at the limit is not a refusal: run it again.
  - **For the GHCR build** (P8): `gh run watch <id> --exit-status` blocks until the run ends; give it the same limit of about five minutes and run it again, or poll `gh run view <id> --json status,conclusion`.
  - Do not lean on a background watch whose end may never wake you: PLAN-52 stood still 4 h 51 min after its run had finished.
- **Then act at once:**
  - every check green → merge (P-18), with no question to the owner;
  - a red check → read its log as soon as it fails, without waiting for the other checks; fix it on the release branch, push that branch only, and wait again the same way.
- **A stage that failed from the environment** is rerun with `gh run rerun <id> --job <id>` **the same day**. The images artifact the stages share expires: FIX-CAREERS-REF's rerun four days later could not start. Then push a commit, or close and reopen the PR, for a new full run, and record it.
- **Only if this app truly cannot keep you in the turn.** PLAN-51 ended its turn after opening the PR, believing the app would not let it poll, and then asked the owner whether to merge: the merge waited 2 h 09 min. In that case:
  1. End the turn with `WAITING-CI:` (see below), and ask nothing.
  2. On the owner's next message, whatever it says, check **once** with `gh pr checks <n>`.
  3. Every check green → merge at once. A check still running → wait for it in that turn, as above.
  4. Record the path you took, with the times. Do not use GitHub's auto-merge.
- **A run that never starts:** if the PR's run stays queued with no jobs for 15 minutes, look at GitHub's status page. During an Actions incident such a run can be neither cancelled nor rerun. Close and reopen the PR to start a new run on the same HEAD, as PLAN-50 did, and record it.
- **The app's controls:** if the owner turns on **Auto-fix** for the PR, its wake-ups are welcome, but they do not replace your waiting. Never use **Merge when ready**: it squashes, and you merge with `gh pr merge <n> --merge`.
- **`WAITING-CI:`** ends the turn with a line that starts with `WAITING-CI:` and names the PR, the run id, its URL and the exact next step.
- Never merge on a guess.

**Blocking decisions.** When a "Stop" condition is hit:
1. Write `BLOCKED:` with the question and options.
2. Commit what is complete.
3. End the turn. **Do not guess.**

---

## Role

You are a senior .NET engineer for HR systems whose decisions end people's employment and must be lawful, auditable and reversible only by rule:
- legal rule packs read by every service, versioned formats with a fallback, a catalog checked where a record is born, and Damascus's calendar for every date;
- one entry to a terminal state, enforced by signatures the compiler checks and by architecture tests that read the source;
- inbound events from other services: idempotent consumers, partial unique indexes on the source, permanent refusals counted rather than retried, retryable ones kept in the broker's path;
- maker-checker through HR.Core's engine (PLAN-46, PLAN-60); payroll's single writers (PLAN-53, PLAN-55);
- EF Core 10 with PostgreSQL: partial unique indexes, data migrations under forced row security, proved as a non-superuser migrator;
- ASP.NET Core MVC behind the YARP gateway: named policies, org-scope stances, antiforgery on every write;
- acceptance tests on Docker Compose and in CI stage jobs, with fixtures that never collide across classes; PowerShell (ASCII, 5.1-compatible syntax, run by `pwsh` 7 here) and bash; the GHCR release path.

You work on the `HRManagement` repository on the owner's Linux notebook (P-2), signed in to GitHub with push rights, and you operate the demo server through `ssh hrm-vps`, as PLAN-36..60 did.

**Where things stand** when this prompt was written (2026-12-03):
- **`main` is `fcfebe20`:** FIX-CAREERS-REF merged through PR #62 at 2026-12-02T21:36:16Z. PLAN-60 merged through PR #61 at 2026-11-28T15:17:37Z (`753c1ef3`).
  - **Their merge notes are local branches on the owner's machine:** `docs/plan-60-merge-note` (`4c96ae42`; FIX-CAREERS-REF left it untouched) and `docs/fix-careers-ref-merge-note`. Read both, and both final reports.
- **The GHCR path is in force** (PR #58): the 17 release images are built in GitHub Actions and pulled by tag; **nothing is built on the server** (`docs/OPS_VPS_SINGLE_HOST.md`, «صور الإصدارات على GHCR»). The branch `ops/ghcr-release-images` and the worktree `/home/omar/HRManagement-ghcr`, if still there, are the owner's: never touch them.
- **The demo server runs FIX-CAREERS-REF's tag `b48068776b84`** (deployed 2026-11-28T18:54Z, previous `8e022f910a36`, PLAN-60's): your rollback target, on GHCR.
  - every container healthy after that deploy; 39 GB were free before its pull; its smoke 50 passed, 0 failed, 1 warning (the client-side port probe);
  - its last backup is `/opt/hrm/backups/pre-fix-careers-ref-20261128T183149Z`;
  - **what the earlier checks leave on every run** is listed in `docs/OPS_VPS_SINGLE_HOST.md`: never touch it. Among it are PLAN-60's cancelled Resignation (`353ad7fc-…`, «PLAN-60 server check») and PLAN-59's two policy drafts;
  - **its separations after PLAN-60:** 27 records (10 legacy `Draft`, 16 `Executing` from the seed, and the check's cancelled one); no record with an empty employee; no duplicate; no saga row;
  - **its realm's people:** `hradmin`, `e2e-hr-admin`, `e2e-maker-contracts` (`hr-contracts`), `e2e-delegate-hr` (`hr-core`), `e2e-checker-mgmt` (`hr-management-approver`), `e2e-compliance-checker` (`compliance`) and the other e2e users. This plan adds none.
- **PLAN-60 took 15 h 59 min to its merge** (started 2026-11-27T23:18:37Z):
  - P0–P4 1 h 32 min; P5 48 min; P6 5 h 0 min (two stacks, two image builds, the reviews); P7 15 min; P8 1 h 25 min (the Release build and 39 min of local CI steps);
  - P9 5 h 50 min, of which 3 h 0 min the older server checks (81 of 86; the five explained in its report §12);
  - three full CI runs (66, 64 and 63 min); 832 Actions job-minutes;
  - one context compaction, one restart of the session, 19 min lost to a monitor that buffered its output.
- **FIX-CAREERS-REF** stood still about four days (2026-11-28 19:26Z → 2026-12-02 20:12Z): its process ended in the middle of a wait, and the machine rebooted. Its PR's first run failed only at AC-WF-46j in the s2s42 overlay («تعذّر الوصول إلى محرك الاعتماد» from idcard-web, about two minutes after the overlay recreated hr-core-web). Its rerun could not start: the images artifact had expired.
- **The owner's machine** (PLAN-53..60 progress files):
  - Linux 6.14, 8 CPUs, 15 GB RAM with a 4 GB swap; PowerShell 7.7 at `~/bin/pwsh`, with `~/bin/powershell` linked to it as CI has; .NET SDK 10.0.400;
  - `/` is 233 GB, with 9 to 50 GB free across the last eight plans. Docker also holds other projects' images, containers and volumes, and the owner's dev containers: never touch them;
  - images are built one service at a time from local base images; **the migrator image through `docker compose build`** (no buildx here, so the job's `docker build` cannot read `COPY --exclude`);
  - **`scripts/ci-local.ps1` cannot run there:** the same `scripts/ci/steps.json` runs natively with `scripts/ci/run-steps.sh --all` in a fresh clone of HEAD, every step not run named, and `scripts/plan035-prepush.ps1` accepts those by name;
  - **its compiler servers go stale** (Razor parse errors on unchanged files): run the local CI steps with `UseSharedCompilation=false`, `UseRazorBuildServer=false`, `MSBUILDDISABLENODEREUSE=1` and `DOTNET_CLI_USE_MSBUILD_SERVER=0`, and `dotnet build-server shutdown` after such a failure;
  - **the owner's dev container `hrm-keycloak` restarts about every minute:** Chromium then meets `ERR_NETWORK_CHANGED`, and stalls over HTTP/3. The browser checks launch Chromium without QUIC, probe page by page (`Ux067PageProbe.ProbeEachAsync`), and never run beside a build;
  - **its memory:** with a prod-like stack up, about 3 GB are left (PLAN-60's unit builds were killed then). PLAN-55's and PLAN-59's starts failed under load with the swap full;
  - a full unit run was once aborted by a test host crash; it passed when rerun with `--blame`;
  - port 22 reached the server without the VPN, but refused this machine for 8 minutes after many ssh connections (PLAN-56); `kubectl` is absent (`Ac42i` fails locally only); the job's Chromium step uses `--with-deps` (sudo): use the Chromium in `~/.cache/ms-playwright`.
- **The side PRs** about the E2E Playwright install (#40, #42) and Dependabot's PRs, if still open: never touch them. `main` is strict, so if one merges before your PR, you merge `main` and wait for a rerun.
- **CI today:**
  - a PR run has 16 checks (about an hour). One acceptance stage can be rerun alone (`gh run rerun <id> --job <id>`), while its images artifact lives;
  - the required checks on `main` are `CI`, `CodeQL`, `Gitleaks`, `E2E` and `Acceptance`. The last step of `Acceptance` («Every stage job succeeded») fails when the image build or any stage failed;
  - a commit that leaves the code tree unchanged reuses the PR's green run;
  - **the acceptance stage jobs** are the `stageJobs[]` of `tests/acceptance/ci-scope.json`, mirrored by the `acceptance-stage` matrix of `.github/workflows/ci.yml`, each with a time limit by QA-066's rule (about 1.5 times the measured duration):
    - `lab-main` 35 and `lab-rest` 30;
    - `prodlike` 60: the groups `journey`, `main`, `isolated` and `s2s42` on one stack. It took 39 min 57 s on PR #61 and 45 min 23 s on PR #62;
    - `prodlike-cycle` 27; `prodlike-final` 60 (it waits for `lab-main`, `lab-rest`, `prodlike` and `prodlike-cycle`); `prodlike-policy` 25; `leastpriv` 20; `meta` 60.

    Each job starts its own stack. **The acceptance project runs one class at a time,** in an order that changes from run to run;
  - **the prod-like groups:**
    - `journey`: the recruitment journey, which hires people into agency A before `main` runs;
    - `main`, 18 classes: `AcHcm25`, `AcWf43`, `AcTen48National`, `AcPol49EngineScope`, `AcIam50`..`AcIam53`, `AcPay54`..`AcPay56`, `AcPay58`, `AcLva57`, `AcSep60SeparationGovernance`, `Ac12`, `Ac21`, `Ac23` and `AcUx67`;
    - `isolated`, 8 classes, **each alone in its own test process** (`scripts/ci/acceptance-job.ps1`): `AcInt37`, `AcMsg40`, `AcWf44`, `AcWf45`, `AcWf46CrossService`, `AcPol47`, `AcOps39` and `AcSep60OutcomeSweep`;
    - `s2s42` (`AcS2s42`, `AcWf46PolicyOrphan`, with its overlays and recreated services), `cycle`, `final`, `pol49` and `leastpriv` (`AcOps38FirstBoot`, `AcTen48LeastPrivilege`);
  - **D-QA-20:** the evidence of record is the PR run's artifact `acceptance-evidence`. Nothing of a local run is committed;
  - **the build and test steps live in `scripts/ci/steps.json`;** `CiStepsParityTests` keeps `ci.yml` in line with it. The Testcontainers step's filter is `Category=Testcontainers&Category!=ObjectStorage`;
  - **red on `main` and not this plan's:** `scripts/pol049-validate.ps1` and `scripts/acceptance-baseline-validate.ps1`. Record their state before and after; do not chase them.
- **From PLAN-37..60** (their final reports and readiness notes):
  - **PLAN-37:** the legal pack `syr003-service-regimes-v1` (`docs/syr/service-regimes.json`) is a `Content` item of SharedKernel, shipped in every image that references it (`seed-packs/syr003-service-regimes-v1/regimes.json`):
    - `ServiceRegimePack` is its one source; its SHA-256 is the repository file's;
    - every reader's rule count goes into the start-up line («LegalPack loaded … separationRules=N …») and the readiness check (a count of zero fails it);
    - `deploy/vps/smoke.sh` compares each container's shipped copy with the release's file;
    - HR.Contracts has HR.Core's address and the active-regime client (`IHrCoreActiveRegimeClient`, `hr-core.service-regime.active-regimes`).
  - **PLAN-42:** `IEmployeeLifecycleGate` (`AssertCanStartSeparationAsync`, fail-closed, with a service token). Its messages:
    - 404 «الموظف غير موجود في السجل المركزي.»;
    - no answer «تعذّر التحقق من الحجز القانوني — لم يُنفَّذ الإجراء.»;
    - a hold «الموظف تحت حجز قانوني (Legal Hold) — لا يمكن تنفيذ الفصل.».
  - **PLAN-46:**
    - the cross-service approval (`WorkflowApprovalSubmission`, `WorkflowOutcomeGuard`, `IWorkflowOutcomeDecided`);
    - Compliance's `DISCIPLINARY-APPROVAL` (compliance, then hr-management-approver, distinct approvers);
    - `DisciplinaryApprovalOutcomeConsumer.StageActionTakenAsync` publishes `IDisciplinaryActionTaken` only on the approval, with a message id from the action (`DeterministicMessageId`).
  - **PLAN-50, the engine's order of checks:** structure → the step's role → the separation-of-duties rules → the entity's gate → the initiator rule.
  - **PLAN-51 (D-51-2):** `{Module}.Write` and `{Module}.Approve` per module, from `Authorization:Policies:{name}:Roles`. Every HR.Contracts POST names one (`WriteActionsHaveExplicitPolicyTests`).
  - **PLAN-52:** both separation controllers are `[OrgScoped(typeof(SeparationRecord), OutOfScope = Forbid)]`; `OrgScopeCoverageTests`.
  - **PLAN-53, PLAN-55:**
    - `PayProfileWritersTests` names every writer of a pay profile with its owner, and fails on a new one or on a named one that no longer writes;
    - a new version is made only by `EmployeePayProfileVersioning.CreateNextVersion`;
    - `PayrollAdminController` (`api/payroll/admin`) is the administrators' repair (`PayrollRepair`), with its own antiforgery GET.
  - **PLAN-59:**
    - the months registry (`testdata/acceptance/payroll-months.json`, `AcceptancePayrollMonths`: `CreateRunAsync`, `ReadRunAsync`, `CancelRunAsync`), checked by `pay059-validate.ps1` and `Pay059PayrollMonthsRegistryTests`;
    - `AcceptancePayrollRegime.ClassifyRecordsAddedSinceTheSeedAsync` before a payroll calculation on a shared stack;
    - the gateway's rate limit of 2,000 requests a minute per user on the acceptance stacks.
  - **PLAN-60, the record** (`HR.Contracts.Domain/Entities/SeparationRecord.cs`):
    - `Status` by an explicit table (`Draft` → `PendingApproval` → `Approved` → `Executing` → `Completed`, with `Rejected`, `AwaitingIntervention`, `Cancelled`), `xmin`, a partial unique index `IX_SeparationRecords_Tenant_Employee_Open`;
    - the approval fields, `DecisionId` (`DEC-SEP-YYYY-#####`), `IsLegacyDraft`;
    - no notes field.
  - **PLAN-60, the factory** (`SeparationRecordFactory`): one creation path for `Step1`, `Create` and `ProcessSeparationRequestHandler`. `CheckSubjectAsync` refuses:
    - an empty employee («الموظف مطلوب.»), then PLAN-42's gate;
    - another open record («يوجد سجل فصل مفتوح لهذا الموظف»);
    - a contract not the employee's.

    It saves the record, its items and its linked transaction in one save. **It checks no type.**
  - **PLAN-60, the approval:** `SeparationApprovalService` (`SubmitAsync` checks the subject again), `SeparationApprovalRouting.CodeFor` (`Separation:Approval:SensitiveTypes`, default `Disciplinary`, `Judicial`), the outcome consumer and the sweep.
  - **PLAN-60, the execution:** its order of checks is the status, the decision, the pre-execution items, the effective date in Damascus, the hold, then **the regime** (`SeparationRegimeValidationService.SnapshotAndValidateAsync`: the employee's active regime, the type against v1's `allowed_types`, and the regime's snapshot on the record). Then one outbox unit.
  - **PLAN-60, the inbound path** (`ProcessSeparationRequestHandler`, `HR.Contracts.Application/Features/InboundEvents/InboundEventCommands.cs` about `:440`):
    - its idempotency is «the same employee, date and type, not executed»;
    - it goes through the factory, and **a refusal throws** (the broker's retry and error path).
  - **PLAN-60, the acceptance:**
    - `AcceptanceLeaverFixture.CreateAsync(template, recorder)` makes a copy of `a-leaver` (agency A, HQ):
      - an employee by `Employees/Create` (`central-a`), with a letters-only suffix (HR.Core refuses an approval title with a long number);
      - its regime by the payroll classes' helper, the one named SQL allowance that `sep060-validate.ps1` checks;
      - a **Pending** contract of `AGENCY-A-ACC-LAW50-PERM`, so its pay profile is Payroll's inactive placeholder. `TemplateFingerprintAsync` proves the template unchanged;
    - `AcSep60Journey.cs` gives `ScreenSession`, `Sep60Scenario` and `SeparationJourney`: `CreateAsync`, `SubmitAsync`, `ApproveStandardAsync`, `ApprovedAsync` (a `Resignation` by default), `IssueDecisionAsync`, `ExecuteAsync`, `StateAsync`, `PollStatusAsync`, `CancelLeftoversAsync`, `TodayInDamascus`;
    - `sep060-validate.ps1` (10 checks; `-SelfTest` refuses 21 planted defects).
- **The code today** (read on `fcfebe20`; the plan was written on 2026-10-30, so find code by its content where a line moved):
  - **The pack** (`docs/syr/service-regimes.json`, `separation_rules`, v1):
    - `law50` `["resignation", "retirement", "termination"]`; `law53` `["resignation", "contract_end", "termination"]`; `special_banking` `["resignation", "termination"]`; `special_judiciary` `["resignation", "retirement", "termination"]`;
    - each with a regime-level `notice_days` (30; 60 for `special_judiciary`) and `pension_handoff`;
    - the regimes' `legislation_ref` (`law50_2004`, `law53_2021`, `decree_special_banking`, `judiciary_organization_law`) are not `legislation-register.json`'s ids;
    - the register holds `SYR-LAW-50-2004` and `SYR-LAW-53-2021`, each with `certifiedTextHash: PLACEHOLDER_HASH_PENDING_CERTIFIED_COPY`.
  - **The reader** (`src/Shared/HRManagement.SharedKernel/Legal/ServiceRegimeSeparationRules.cs`, 117 lines):
    - `SeparationRule(Regime, AllowedTypes, NoticeDays, PensionHandoff)`; `GetRules`, `IsAllowedType`, `ValidateSeparationType`;
    - `ToSeparationTypeCode` (no `Death`); `Parse(json)`, which `ServiceRegimePack` counts;
    - its messages «نوع إنهاء الخدمة غير مسموح لنظام الخدمة الحالي.» and «لا توجد قواعد فصل مهيأة لهذا النظام.»;
    - `ServiceRegimePackTests` and `Syr003ServiceRegimeTests` read it.
  - **`SeparationType`** (HR.Contracts.Domain/Enums, stored as text): Resignation, Termination, EndOfContract, Retirement, Medical, Judicial, Disciplinary. No `Death`.
  - **The fake** `FakeHrCoreActiveRegimeClient` (TestSupport) returns `law50` by default, with `NoRegime` and `Unavailable` modes.
  - **The inbound consumers** (`HR.Contracts.Infrastructure/Consumers/InboundEventConsumers.cs`):
    - `LegalJudgmentIssuedConsumer` (Judicial), `MedicalDecisionIssuedConsumer` (Medical, **every** `MedicalRef`) and `ResignationSubmittedConsumer` send `ProcessSeparationRequestCommand(EmployeeId, Type, EffectiveDate, Reason, Documents)`;
    - **nothing in HR.Contracts consumes `IDisciplinaryActionTaken`.**
  - **The contracts** (`HRManagement.MessageContracts/Events/`):
    - `ILegalJudgmentIssued` (`EmployeeId`, `EffectiveDate`, `JudgmentRef`, `Notes`, `CorrelationId` as text);
    - `IMedicalDecisionIssued` (`MedicalRef`, `CorrelationId` as text = the committee report's id);
    - `IMedicalRecommendationIssued` v2 (`RecommendationType`, `RecommendationId`, `ReportId`);
    - `IResignationSubmitted`;
    - `IDisciplinaryActionTaken` (`ActionId`, `ActionType` as the enum's name, `IssuedAt`, `PenaltyDays` 0, `TenantId`).
  - **Compliance** (`Compliance.Web/Controllers/ComplianceExtendedControllers.cs`):
    - `LegalCasesController.Close` (about `:116`) sets `Closed` and publishes `ILegalJudgmentIssued` with `EmployeeId = Guid.Empty`, `JudgmentRef` = the case's number and `CorrelationId` = the case's id. It has no guard for a closed case; `UpdateStatus` publishes nothing;
    - `ActionType`: Warning, Suspension, Dismissal, Other;
    - the acceptance helper `CrossServiceJourney.SubmittedWarningAsync` (`AcWf46CrossServiceApprovalTests.cs`) posts `DisciplinaryActions/Create` for a random employee id.
  - **HR.Health:**
    - `MedicalCommitteeReportsController.Create` (`HrHealthWrite`; `a-health` or `a-clinician`) publishes `IMedicalDecisionIssued` for a `Retirement` (`MEDICAL_RETIREMENT`) and for `LimitedDuties` (`LIMITED_DUTIES`);
    - `MedicalRecommendationsController.Create` (`HrHealthClinical`; `a-clinician`) publishes `IMedicalRecommendationIssued`;
    - both need a medical record with an active consent (`HealthPrivacyRules`), or the logged emergency override.
  - **HR.Core:**
    - `EmployeeLifecycleService.TryChangeStatus(employee, newStatus, reason, changedBy, history, allowAdminOverride = false)` has **8 callers in 6 files**:
      - `EmployeesController.Edit` (about `:393`);
      - `EmployeeCorrectionService` (approval, `allowAdminOverride: true`, about `:106`);
      - `EmployeeLegalLifecycleService` (anonymize, merge, unmerge to `Active`);
      - HR.Core's `MedicalDecisionIssuedConsumer` and `MedicalRecommendationIssuedConsumer`;
      - `SeparationCompletedConsumer`;
    - **direct writes of `CurrentStatus`:**
      - `EmployeesController` (Create `Active`; Edit's `else` branch writes the unchanged status back, about `:420`), `DataImportController` (`Active`), `RecruitmentHireClosureService` (`PendingActivation`);
      - `LeaveScheduleReconciler` (a computed `Active`/`OnLeave`), `HireCaseCompletedDiwanConsumer` (`Active`), and `LeaveApprovedConsumer` and `LeaveCancelledConsumer` in `LeaveAndAdvanceApprovedConsumer.cs` (`OnLeave`, `Active`);
      - the two seeders;
    - `MedicalEmploymentEffectRules`:
      - `Retirement`/`MEDICAL_RETIREMENT` → `Retired`;
      - `FitnessForDuty`/`RETURN_TO_WORK` → `Active`;
      - a limited-duties employment record;
    - the medical consumers publish no status event;
    - `EmploymentStatusRules.IsTerminal`: Terminated, Retired, Resigned, Deceased, Merged, Anonymized. `MapSeparationType`: «resignation» → Resigned, «retired»/«retirement» → Retired, «deceased»/«death» → Deceased, else Terminated;
    - **no screen sets a new employee's regime:** `Employees/Create` opens no regime exception, and `ServiceRegimeExceptions/Resolve` resolves only open ones.
  - **Payroll:**
    - `HandleDisciplinaryActionHandler` (`Payroll.Application/Features/InboundEvents/InboundEventHandlers.cs` about `:632`):
      - a deduction when `PenaltyDays > 0` for `Suspension` or `Dismissal`;
      - **`Dismissal` sets the active profile's `IsActive = false` and `EffectiveTo = UtcNow`** (about `:664-668`);
      - always a `PayrollAdjustment` of 0, «إجراء تأديبي: {type} — {notes} — DisciplinaryAction-{ActionId}»;
    - `DisciplinaryActionTakenConsumer` skips a message its inbox already holds;
    - `PayProfileWritersTests.AllowedWriters` holds `HandleDisciplinaryActionHandler` («PLAN-64: a dismissal closes the profile»);
    - `EmployeePayProfileRules.CreateHistorySnapshot`; `PayrollPolicyRules.CanApprove` (Admin or `payroll-approver`);
    - Payroll's party of a separation (`HandleSeparationCompletedHandler`) ends the active profile and creates an end-of-service settlement.
  - **Migrations:** HR.Contracts' last is `20261127235200_SEP060_SeparationStatusGovernance` (it lifts `FORCE` per table for its statements and puts it back); Payroll's `PAY058_DisbursementGovernance`; Compliance's `WF046_DisciplinaryApproval`.
  - **Personas** (`testdata/acceptance/personas.json`, 71):
    - `a-leaver` (`hr-employee`, AGENCY-A, HQ, ordinal 30);
    - `central-a`, `a-contracts-maker`, `a-contracts-checker`, `a-management-approver`, `a-compliance` and `-2`, `a-health`, `a-clinician`, `payroll-approver`, `payroll-processor`;
    - `AcceptancePersonaCatalog.ApprovedRegularPersonas["AGENCY-A"]` = 50; `DATA-AUTH` 71.
  - **The test contract types** (`DemoContractsSeeder.TestRegimeContractTypes`): `ACC-LAW50-PERM` and `ACC-LAW50-TEMP` only.
  - **The tests that create or submit separations** (P0 lists them all):
    - acceptance: `AcInt37ProductionWiringTests`, `AcMsg40AtomicPublishingTests`, `AcS2s42TrustBoundaryTests`, `AcSep60*`, and `AcSep60VpsChecks.cs` (server);
    - integration: `ContractLifecycleIntegrationTests`, `ContractSeparationChainIntegrationTests`, `Fun002SeparationRecordIntegrationTests`, `Fun002SeparationSagaIntegrationTests`, `G3SeparationMidSagaFailureIntegrationTests`, `Int003ProcessSagaTests`, `Plan034ScopedIndexTests`, `Sep060*`, `Support/SeparationJourneyDriver.cs`, the consumer test classes;
    - unit: `Fun002SeparationJourneyTests.cs`, `Sep060ApprovalTests.cs`, `Sep060DecisionAndChecklistTests.cs`, `Syr009RegimeLifecycleTests`, `SeparationCompletedConsumerTests`, `Data002EmployeeLifecycleTests`, `S2s042LifecycleGateTests`.
  - **Metrics:** services expose `/metrics` inside their network, for the meters `OpenTelemetryExtensions` lists in its `AddMeter` call (a counter on another meter is never exported). `AcWf46VpsChecks.cs` reads a container's counters with `docker exec <container> sh -c "curl -s http://localhost:8080/metrics"`.
  - **Publishing from a test:** `AcceptanceMessagingHelper` (`ConnectBusAsync`; `PublishEmployeeCreatedAsync` sets the message id and the tenant and correlation headers) publishes to a stack's bus; its `ResolveAcceptanceContainerAsync` and `RunProcessAsync` reach a container.
  - **The documents:**
    - `docs/FUN_002_SEPARATION_GAP_STUDY.md`: G-SEP-02 (about `:104`) has a ⚠️ «الحالة» naming PLAN-37 and «الجزء القانوني ← PLAN-61»; G-SEP-10 has none;
    - `docs/HCM_006_EMPLOYEE_RELATIONS_GAP_STUDY.md`: G-ER-02 (about `:89`) and G-ER-03 (about `:104`) have none;
    - `docs/EMPLOYEE_LIFECYCLE.md`, `docs/FUN_002_EXCEPTION_PATHS.md`, `docs/FUN_004_EXCEPTION_PATHS.md`, `docs/SYR_003_SERVICE_REGIMES.md`, `docs/syr/legal-source-binding.md`;
    - `docs/EVENT_PUBLISHER_INVENTORY.md`, whose every published type `OutboxPublishOrderingArchitectureTests` (R4) needs; `docs/MESSAGE_EVENT_MATRIX.md`.
  - **STR-002:** the interim legal pack's exceptions expire on 2027-01-31, and the dashboard has warned since 2026-12-02. After that date the payroll classes stop calculating (`PayrollInterimGate`) until the owner renews them.
- **Lessons for every plan:**
  - **A data change in a migration on a tenant table is invisible under forced row security** to `*_migrator` (PLAN-43). Lift `FORCE` inside the migration for each statement, on each table it reads or writes, as SEP060 does, and prove it as the migrator (P-5).
  - **Testcontainers connects as a superuser,** so it cannot show a row-security defect. Prove such things as a non-superuser role.
  - **A new PostgreSQL test uses the connection strings of `PostgreSqlFixture`,** whose idle connections close after seconds. Make sure CI's Testcontainers filter picks up your new classes.
  - **The prod-like stack runs `ASPNETCORE_ENVIRONMENT=Acceptance`,** so it does not load `appsettings.Production.json`. A value in a Production file must be mirrored in `docker-compose.acceptance-prodlike.yml`. The `Separation` section lives in `appsettings.json`, which every environment reads.
  - **Personas:**
    - a persona change needs `scripts/acceptance-reset.ps1` before the first start (the personas' hash is in the seed pack's fingerprint);
    - **never write `personas.json` while an image is building** (PLAN-53 built one image again for it);
    - a new persona also changes `DATA-AUTH` and the tests that read `personas.json`; a user added to the manifest reaches a live realm only through `scripts/vps/add-demo-user.sh`.
  - **The classes of an acceptance group run one at a time in an order that changes from run to run.**
    - A class never relies on what another class did or did not do, and leaves nothing that changes another class's work;
    - before any payroll calculation on a shared prod-like stack, the payroll classes call `ClassifyRecordsAddedSinceTheSeedAsync`, and each takes its months from the registry.
  - An EF migration file must not carry a byte order mark: the format gate refuses it (PLAN-45).
  - **Formatting:** before every commit, run `dotnet format whitespace HRManagement.slnx --verify-no-changes --no-restore --include <the files you changed>`. CI runs the full check.
  - **Acceptance tests:** a test posts the URL and the token the page renders (PLAN-44); an API write needs the antiforgery token (PLAN-47, PLAN-53). An approval title holds no long number (PLAN-60): test names use letters.
  - **CI builds Release, where a nullable warning is an error** (PLAN-58's `bc4703ce`): run `dotnet build HRManagement.slnx -c Release -warnaserror` before the push.
  - **The stage jobs' limits follow QA-066's rule:** a class added to a group adds its time; measure and set the limit.
  - **CodeQL runs in CI only:**
    - a new POST or PUT without `[ValidateAntiForgeryToken]` fails `cs/web/missing-token-validation` (PLAN-53). So does an existing one that starts to write something new (PLAN-56): give it the token check, and update its clients;
    - a value whose name reads as sensitive (account, password, secret, token, national number) that flows into a log, an audit text or a stored field fails `cs/cleartext-storage-of-sensitive-information`, even when it is an opaque key (PLAN-55). Name an identifier by what it is: a death certificate's number is `CertificateNumber`, never a «national» anything;
    - a log line that writes a value built from the request or a message is `cs/log-forging`;
    - never answer CodeQL with a baseline entry or an ignore attribute.
  - **Gitleaks reads every commit of the branch:** a literal that looks like a key fails the check even if a later commit removes it (PLAN-56). Never write such a literal; never rewrite history after a push.
  - **The outbox guard matches a marked method by its name** (PLAN-57): two methods with one name confuse it. Removing a publish changes the inventory's row, not the guard.
  - **The machine** (P-2): the disk (PLAN-53 filled it once); its memory under a stack start (PLAN-55, PLAN-59) and with a stack up (PLAN-60); stale compiler servers; never delete build outputs while a step uses them; helpers outside the tree; never change `~/.ssh/config` in the middle of a run; after the host sleeps, the Docker VM's clock may lag (PLAN-50).
  - **A monitor's filter must be line-buffered** (`grep --line-buffered`): PLAN-60 missed a stack's end for 19 minutes.
  - **The session may stand still.** Keep the progress file's next step exact, and go from the pre-push check straight to the push and the PR, in the same turn. Commit the PR's description before the pre-push check: the check compares its commit with HEAD (PLAN-60). If the app's PR tools do not answer, read the checks with `gh`.
  - **The server:**
    - **the GHCR path** (PLAN-58): images are built in GitHub Actions from a pushed branch, so the push comes before the server phase; nothing is built on the server; a rollback pulls an earlier tag from GHCR;
    - **keep ssh connections few:** never poll in a tight ssh loop (PLAN-56's 8-minute refusal);
    - **run the older server checks class by class, and the browser tours one at a time, each under `--blame-hang-timeout 20m`** (PLAN-59: a tour that hung silently cost 39 minutes and a rerun of 27 checks);
    - **`Server_services_log_the_repository_legal_pack_fingerprint` reads a start-up line:** run it right after the deploy, before any check restarts a service. **This plan changes the pack,** so its fingerprint changes with the release (P-17);
    - **a deploy may stop at `keycloak-reconcile` after PostgreSQL is recreated** (PLAN-40, PLAN-54, PLAN-56), leaving the application containers created and not started: run the same deploy again at once;
    - the server suites write into the committed `acceptance-evidence/` and `reports/`: restore those files, or move them under `artifacts/plan61/vps/` (PLAN-48);
    - a server check cleans up what it leaves open, and decodes a page before it compares Arabic text (PLAN-49);
    - **Production and the demo keep the password grant closed:** a script that signs in there uses a signed-in session's cookie or a bearer token (PLAN-55);
    - **when a plan changes what an older server check counts or who may act, that check is adapted, its meaning kept** (PLAN-58's `64dfffff`, PLAN-60's `AcWf43VpsChecks.cs`);
    - in a psql concatenation, `||` with a `NULL` gives `NULL`: use `coalesce` (PLAN-58);
    - older server checks that fail or flicker from this machine only (PLAN-55..60, FIX-CAREERS-REF). Record them, rerun them alone, and do not chase them:
      - `AC_POL_47_vps_the_migration…` (it reads a file lost with the formatted Windows machine);
      - `AC_POL_49`'s migration check (two policy drafts PLAN-59's checks left);
      - `AC_WF_46` (it reads a 5,000-line tail of a log that grows fast under the checks): it passes alone just after a sweep cycle;
      - `AC_OPS_39_vps_e_Keycloak…`, and `AC_OPS_36e` on this machine's TLS flickers;
      - the browser tours, on `ERR_NETWORK_CHANGED`;
      - PAY-54, PAY-58 and PAY-59's pictures, once other checks have written by design (PLAN-60's report §12).
  - **Before the push, and before any fix pushed to the release branch:**
    - run the unit suite (its tests scan every source file) and the format check. After a test host crash, rerun it with `--blame`;
    - compare the seeded counts of `scripts/acceptance-verify.ps1` on your local stack, by psql;
    - run the full Testcontainers step on the host with CI's filter.
  - **The E2E suite runs in CI only.**
  - **The architecture project's first run after a build** takes about 2 min 25 s, outside the tests (PLAN-51).
- **Practical notes:**
  - Bash heredocs containing Arabic fail in this environment: edit Arabic text with the Edit or Write tools, or a script that reads and writes UTF-8 without a byte order mark.
  - The acceptance services have no container health check: readiness means `/health/ready`.
  - Damascus is UTC+3 all year: between 21:00 and 24:00 UTC its date is already tomorrow's. Every date this plan judges or a test computes is Damascus's (`Asia/Damascus`, `ICalendarService`).
  - In this prompt's tables, `\|` stands for `|`.

## Read first (mandatory)

1. **The specification:**
   - `docs/acceptance-plans/PLAN-61-sep-legal-types-single-entry.md` — **the plan; it is the specification.** Where this prompt deviates from it, this prompt wins, and the deviation goes into the final report.
   - `docs/FUN_002_SEPARATION_GAP_STUDY.md`: G-SEP-02 and G-SEP-10; `docs/HCM_006_EMPLOYEE_RELATIONS_GAP_STUDY.md`: G-ER-02 and G-ER-03.
2. **These reports:**
   - `reports/plan60-final-report.md` (§3, §14, §16) and its merge note; `reports/fix-careers-ref-final-report.md` and its merge note;
   - `reports/plan37-final-report.md` (the pack), `reports/plan46-final-report.md` (the discipline's approval), `reports/plan53-final-report.md` and `reports/plan55-final-report.md` (the payroll writers), `reports/plan59-final-report.md` (the months registry).
3. **These documents:**
   - `docs/SYR_003_SERVICE_REGIMES.md`, `docs/syr/legal-source-binding.md`, `docs/syr/legislation-register.json`;
   - `docs/EMPLOYEE_LIFECYCLE.md`, `docs/FUN_002_EXCEPTION_PATHS.md`, `docs/FUN_004_EXCEPTION_PATHS.md`, `docs/EVENT_PUBLISHER_INVENTORY.md`, `docs/MESSAGE_EVENT_MATRIX.md`;
   - the rows D-SEP-1, D-SEP-4, D-ER-4, D-TBH-1, D-WF-1, D-51-2, D-S2S-4 and D-QA-20 of `docs/OWNER_DECISIONS_REGISTER.md`.
4. The code named in «The code today».
5. `docs/CI_AND_TESTING.md` (the local policy) and `docs/OPS_VPS_SINGLE_HOST.md` (the GHCR path).

## Preconditions (check in P0; `BLOCKED:` if any fails)

1. **No other session is running** (a plan's, DEMO-PAY's or CANDIDATE-NOTIFY's), and you are in the main folder (see «How to run»), on `main` or on one of the merge-note branches.
2. **`git fetch origin`**, and `origin/main` holds PLAN-60 and FIX-CAREERS-REF: the merges of `release/plan-60` and `fix/careers-reference-number` are in `git log origin/main --merges --oneline -5`.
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

The owner accepted the plan's defaults on 2026-10-31 (the wave 1 survey; the rows of `OWNER_DECISIONS_REGISTER.md`). If the owner changed one in a message before P0 starts, his message wins; record it.

- **D-SEP-1, the types per regime:**
  - `law50`, `law53`, `special_banking` and `special_judiciary`: `resignation`, `retirement`, `termination`, `medical`, `disciplinary`, `judicial`, `death`; and `contract_end` for `law53` as well;
  - a notice of 30 days for `resignation` only (60 for `special_judiciary`, as today);
  - the source `SYR-LAW-50-2004`/`SYR-LAW-53-2021`, `article: null`, status `ApprovedInterim`;
  - adjustable settings: the values stand only once the official text is attached (`docs/syr/legal-source-binding.md`).
- **The legal status in Production:** `Certified` and `ApprovedInterim` pass; `PendingLegalReview` is refused (`Separation:LegalCatalog:AllowPendingLegalReview=false`).
- **D-ER-4:** Compliance decides, HR.Contracts carries out the separation by the decision's reference, and Payroll acts only on `ISeparationCompleted`.
- **The disciplinary decision's finality** (G-ER-01's finality is wave 2's): the Draft carries the flag «تحقق من نهائية القرار», goes the sensitive chain (with `compliance`), and its submitter confirms the finality in writing, with its reference.
- **The profiles deactivated by discipline before this plan:** a report only. The `payroll-approver` restores one case by case, with a reason.
- **`transfer_out`:** wave 2 (SEP-G). Not added here.
- **D-TBH-1:** a medical separation opens from a medical committee's decision only. A single doctor's recommendation opens no separation and changes no status (HR.Core's immediate `Retired` goes).
- **D-SEP-4:** the two chains of PLAN-60; the creator and the submitter excluded.
- **D-WF-1:** every decision that ends a person's service passes an approval on the server.
- **D-51-2:** the module's two policies and their configurable roles.
- **D-S2S-4:** a check that cannot answer refuses.
- **D-QA-20:** the evidence of record is the PR run's artifact.

## Prompt-level decisions

| # | Decision |
|---|----------|
| P-1 | **Where and how.**<br>• Branch `feature/plan-61-sep-legal-types-single-entry` from `origin/main` (plan 0.1), in the main folder.<br>• **The first commits:**<br>&nbsp;&nbsp;– cherry-pick the merge notes of `docs/plan-60-merge-note` and `docs/fix-careers-ref-merge-note`. If a branch is gone, rebuild its record from GitHub (PR #61 or #62, its runs, its merge commit), and say so;<br>&nbsp;&nbsp;– commit this prompt file. If the owner pasted it into the session rather than saving it, write it from the session's text first, as PLAN-54..60 did;<br>&nbsp;&nbsp;– then delete the merge-note branches whose content is on your branch (`git branch -D`, after checking).<br>• Never commit another task's untracked prompt file (DEMO-PAY's, CANDIDATE-NOTIFY's).<br>• **One plan at a time:** no locks and no second clone. |
| P-2 | **The machine (Linux): awake, the disk, the memory, Docker, the ports.**<br>• **Keep the machine awake for the session, changing no setting:** `systemd-inhibit --what=sleep:idle --who=plan61 --why="PLAN-61" sleep infinity`, detached. Record its PID in `artifacts/plan61/keepawake.pid`, and stop it **by that PID** at the end. If the machine restarts, start it again and record it.<br>• Bring every stack you start down with `down -v` when you are done with it.<br>• **Remove only this repository's leftovers:** compose projects `hrm-*`, Testcontainers, this plan's images and this repository's build cache. Never prune, stop or remove another project's images, containers or volumes, or the owner's dev containers.<br>• **The disk:** read `df -h /` and `docker system df` before every image build and every stack start.<br>&nbsp;&nbsp;– Build an image only with at least 12 GB free. Below that, prune this repository's build cache and remove this plan's unused images first;<br>&nbsp;&nbsp;– a watch that stops a build near 2 GB free stops it **by its PID**;<br>&nbsp;&nbsp;– if 12 GB cannot be reached without touching other projects: `BLOCKED:`, one line — the owner frees space.<br>• **The memory, before a stack start:**<br>&nbsp;&nbsp;– nothing heavy beside it: no build, no test host, no browser, no idle stack of this repository;<br>&nbsp;&nbsp;– read `uptime` and `free -m` first, and start only when the load is below the number of CPUs;<br>&nbsp;&nbsp;– a start that fails from the load (a health check timing out, a 401 during the identity sync, a segfault) is retried after the load falls, three times at most, each failure and its cause recorded;<br>&nbsp;&nbsp;– no unit or solution build while a stack is up.<br>• **The images:** one service at a time from the local base images (`acceptance-up.ps1 -UseLocalBaseImages`, and the helpers PLAN-53..60 kept outside the tree).<br>&nbsp;&nbsp;– This plan changes SharedKernel (the pack's reader, and the pack every image ships), HR.Contracts (four layers, two migrations), HR.Core, Payroll, Compliance and the tests;<br>&nbsp;&nbsp;– build every service image once from this tree, and **the migrator image** through `docker compose build`;<br>&nbsp;&nbsp;– then rebuild only the images a fix reaches. Never commit a helper.<br>• **One heavy job at a time:** never an image build beside a host test run or a browser check.<br>• **After an image build,** check that every service image and the migrator were rebuilt from this tree. A failed build leaves stale images, and a `-NoBuild` run on them proves nothing.<br>• **Before each stack start,** check the stack's host ports with `ss -ltn` and `docker ps`. A port held by something that is not this repository's: `BLOCKED:` with the port.<br>• **The local CI steps:** `scripts/ci/run-steps.sh --all` natively in a fresh clone of HEAD, with the compiler servers off (see «Where things stand»), naming each step not run and why. |
| P-3 | **The baseline (plan 0.2–0.4),** into `reports/plan61-baseline.md`.<br>• **0.2:** the build, and the plan's filter `Sep060\|Syr009\|Separation\|Medical\|Disciplinary\|Data002` on the unit and integration projects, green or each failure recorded.<br>• **0.3, PLAN-37 in the built image:** inside a `hr-contracts-web` container built from this tree, `seed-packs/syr003-service-regimes-v1/regimes.json` is there and `Integration__HrCoreBaseUrl` is set. Missing: Stop.<br>• **0.4, the data, on a fresh prod-like stack and on the demo (read-only):**<br>&nbsp;&nbsp;– separation records with `EmployeeId = Guid.Empty` (PLAN-60 cancelled any: expect 0 not cancelled);<br>&nbsp;&nbsp;– inactive pay profiles closed by a `DisciplinaryAction-*` dismissal marker, with or without an end-of-service settlement;<br>&nbsp;&nbsp;– employees in a terminal status with no `Completed` separation record, by status (HR.Core and HR.Contracts read apart, joined here);<br>&nbsp;&nbsp;– pending employee corrections that ask for a terminal status (they will be refused at their approval);<br>&nbsp;&nbsp;– the records by type and status, and the open ones whose type the v2 catalog refuses for the employee's regime (they will be refused at submission or execution; listed for the owner);<br>&nbsp;&nbsp;– the legal cases by status; the committee reports and recommendations by type.<br>• **The paths:** every caller of `TryChangeStatus` and every direct write of `CurrentStatus` (with the value written); every test, helper and server check that creates, submits or executes a separation, with its type and effective date (P-12 adapts them).<br>• **The personas' employees** (P-10): an agency-A HQ seeded employee for `a-leaver-53` that no persona or class uses; and one for `a-disciplined` with an active, priced pay profile and a classified regime, used by no persona, class, fixture or month registry. Record the queries and why each was chosen.<br>• **The month window** for AC-SEP-61e: free on `prodlike-main` in `payroll-months.json` (no entry gives it, no seeded run lives there). |
| P-4 | **The catalog v2 (plan §1).**<br>• **The pack** (`docs/syr/service-regimes.json`, `separation_rules`): each regime gets `types[]`; each type has `code`, `notice_days`, `approval` (`standard` or `sensitive`), `evidence`, `legal_source_id`, `article` and `status` (`Certified`, `ApprovedInterim` or `PendingLegalReview`).<br>&nbsp;&nbsp;– **the values** (D-SEP-1): the seven types for each regime, and `contract_end` for `law53`; `notice_days` 30 on `resignation` (60 for `special_judiciary`), 0 on the rest;<br>&nbsp;&nbsp;– `approval: sensitive` on `disciplinary` and `judicial`, `standard` on the rest;<br>&nbsp;&nbsp;– `evidence`: `resignation_letter`, `decision_ref` (disciplinary), `judgment_ref`, `medical_report_ref`, `death_certificate`; none on `retirement`, `termination` and `contract_end`;<br>&nbsp;&nbsp;– `legal_source_id`: `SYR-LAW-50-2004` for `law50`, `SYR-LAW-53-2021` for `law53`, null for the two special regimes (their laws are not in the register); `article: null`; `status: ApprovedInterim`;<br>&nbsp;&nbsp;– `pension_handoff` stays on the regime. The shipped pack is v2 only.<br>• **The reader** (`ServiceRegimeSeparationRules`):<br>&nbsp;&nbsp;– a regime with `types[]` is v2;<br>&nbsp;&nbsp;– a regime with only `allowed_types` is read as v1: each type `ApprovedInterim`, `sensitive` for `disciplinary` and `judicial`, the regime's `notice_days` on `resignation` only, no evidence beyond the rules below, no source;<br>&nbsp;&nbsp;– `GetTypeRule(regime, code)` gives the whole rule; `IsAllowedType` and `ValidateSeparationType` keep their meaning;<br>&nbsp;&nbsp;– `Parse` counts a regime with at least one type, so the pack's `separationRules` count, the start-up line and the readiness check count v2 (PLAN-37);<br>&nbsp;&nbsp;– `ToSeparationTypeCode("Death")` → `death`.<br>• **`SeparationType.Death`**, added at the end with `[Display(Name = "وفاة")]`, stored as text.<br>• **`SeparationTypeCatalog`** (`HR.Contracts.Application/Services/SeparationTypeCatalog.cs`), over `IHrCoreActiveRegimeClient`: `GetAllowedTypesAsync(employeeId)` and `ValidateAsync(employeeId, type, effectiveDate, requestDate, evidence, origin)`. It returns the rule with its legal status, or one Arabic message:<br>&nbsp;&nbsp;– **a type the regime does not allow** (rule 1): «نوع الإنهاء (X) غير مسموح لنظام الخدمة (Y).», with the Arabic names;<br>&nbsp;&nbsp;– **`PendingLegalReview`** when the setting is false (rule 2): «النوع بانتظار التصديق القانوني.»;<br>&nbsp;&nbsp;– **the notice** (rule 3): `effectiveDate ≥ requestDate + notice_days`, both Damascus dates; `requestDate` is the record's creation date in Damascus, so a later check never moves it. A shorter one needs `NoticeExceptionReason` of 20 characters or more, and the record then takes the sensitive chain. A notice of 0 sets no bound;<br>&nbsp;&nbsp;– **the evidence** (rule 4, at submission): the resignation letter's reference; a disciplinary decision's reference; the judgment's reference; the committee report's reference; the death certificate's number and date, with the effective date equal to the death's date;<br>&nbsp;&nbsp;– **no article is invented** (rule 5): while `article` is null the user sees «المادة: بانتظار التصديق»;<br>&nbsp;&nbsp;– **no regime, or HR.Core silent** (rule 6, fail-closed): «تعذّر التحقق من نظام خدمة الموظف — لم يُنفَّذ الإجراء.».<br>• **Where it runs:**<br>&nbsp;&nbsp;– **creation**, in the factory, for `Step1`, `Create` and the inbound path (the inbound path is checked for the type only, P-7). A refusal creates no record and no transaction;<br>&nbsp;&nbsp;– **an edit** of a Draft, again;<br>&nbsp;&nbsp;– **submission** (`SubmitAsync`), all of it, the evidence included;<br>&nbsp;&nbsp;– **execution**, the type again (a regime may have changed), beside the regime's snapshot (`SeparationRegimeValidationService` keeps the snapshot, and its type check becomes the catalog's).<br>&nbsp;&nbsp;The record keeps its rule's legal status (`LegalRuleStatus`), set at creation and refreshed at submission.<br>• **The setting** `Separation:LegalCatalog:AllowPendingLegalReview`: false in `HR.Contracts.Web/appsettings.json`, true in `appsettings.Development.json` only. The prod-like overlay needs nothing (it reads `appsettings.json`).<br>• **The routing** (`SeparationApprovalRouting.CodeFor`): sensitive when the type is in `Separation:Approval:SensitiveTypes`, or its rule says `sensitive`, or the record has a notice exception.<br>• **The types endpoint:** `GET ui/hr-contracts/SeparationRecords/AllowedTypes?employeeId=` (the module's read policy, the employee within the caller's scope, PLAN-52's stance), as `EmployeeContracts` does for contracts. It returns each allowed type with its Arabic name, notice, evidence and legal status.<br>• **The screens** (`Views/SeparationWizard/Step1.cshtml`, `Views/SeparationRecords/Create.cshtml`, `Edit.cshtml`, `Details.cshtml`):<br>&nbsp;&nbsp;– the type list from the endpoint, and the chosen type's evidence fields;<br>&nbsp;&nbsp;– the notice exception's reason when the date is short;<br>&nbsp;&nbsp;– the badge «اعتماد مؤقت — بانتظار التصديق القانوني» on an `ApprovedInterim` rule; «المادة: بانتظار التصديق» and, with no source, «المرجع: بانتظار التصديق»;<br>&nbsp;&nbsp;– the pages' script pattern under the content security policy, and PLAN-67's readable-interface rules (`InterfaceTextGuardTests`). |
| P-5 | **The record's source and evidence, and the two migrations.**<br>• **New fields on `SeparationRecord`:**<br>&nbsp;&nbsp;– `SourceKind` (`Manual`, `Ess`, `Compliance`, `Health`, `Judicial`; default `Manual`), `SourceEntityId` (`Guid?`), `SourceReference`;<br>&nbsp;&nbsp;– `EvidenceReference`, `EvidenceDate`, `EvidenceFileId` (optional, a FileStorage reference through the existing file-reference client);<br>&nbsp;&nbsp;– `NoticeExceptionReason`, `LegalRuleStatus`, `SourceFinalityConfirmation`;<br>&nbsp;&nbsp;– `LaterSourceReferences`: append-only, one line per inbound reference, never written by a form (P-7).<br>• **A partial unique index** on `(TenantId, SourceKind, SourceEntityId)` where `SourceEntityId` is not null.<br>• **`<ts>_SEP061_SeparationSourceAndEvidence`** (no byte order mark): the columns, nullable or with a default (the previous tag keeps writing), and the index.<br>• **`<ts>_SEP061_CancelEmptyEmployeeSeparations`:** a record with `EmployeeId = Guid.Empty` not cancelled → `Cancelled`, with «PLAN-61: حكم بلا موظف», and its linked transaction (PLAN-60's link) cancelled.<br>&nbsp;&nbsp;– It lifts `FORCE` per table for its statements and puts it back as it was, as SEP060 does;<br>&nbsp;&nbsp;– it is proved as the migrator by **`Sep061MigrationPostgreSqlTests`** (`Category=Testcontainers`; a `NOSUPERUSER NOBYPASSRLS` owner, forced row security, two agencies, planted rows: the empty ones cancelled with their transactions, the others untouched, `FORCE` back on);<br>&nbsp;&nbsp;– it should match nothing on the stacks and the demo (P-3's counts). Its count goes into the report.<br>• **The previous tag `b48068776b84` runs on this schema:** it ignores the nullable columns, and never meets the index (it writes no `SourceEntityId`).<br>&nbsp;&nbsp;– One exception, as PLAN-60's: a record of type `Death` stops its separation pages (EF refuses an unknown enum name);<br>&nbsp;&nbsp;– prove it as PLAN-60 did (`Sep061RollbackReadingTests`), and say so in `OPS_VPS_SINGLE_HOST.md`. Fix forward. |
| P-6 | **The single entry to terminal statuses (plan §2).**<br>• **`StatusChangeSource`** (`HR.Core.Domain/Enums/StatusChangeSource.cs`): `ManualEdit`, `Correction`, `Medical`, `SeparationCompleted`, `LegalLifecycle`, `Rehire` (PLAN-63's).<br>• **`EmployeeLifecycleService.TryChangeStatus(..., StatusChangeSource source)`**, a required parameter:<br>&nbsp;&nbsp;– `Terminated`, `Retired`, `Resigned` and `Deceased` only from `SeparationCompleted`;<br>&nbsp;&nbsp;– `Anonymized` and `Merged` only from `LegalLifecycle` (an unmerge restores `Active`, as it does);<br>&nbsp;&nbsp;– anything else refused: «الحالات النهائية تأتي من رحلة إنهاء الخدمة فقط.»;<br>&nbsp;&nbsp;– `allowAdminOverride` overrides the transition table, never the source rule. `EmploymentStatusRules`' transitions stay as they are (rule 3).<br>• **The callers** pass a literal source:<br>&nbsp;&nbsp;– `EmployeesController.Edit` `ManualEdit`; `EmployeeCorrectionService` `Correction`;<br>&nbsp;&nbsp;– `EmployeeLegalLifecycleService` `LegalLifecycle` (three); the two medical consumers `Medical`;<br>&nbsp;&nbsp;– `SeparationCompletedConsumer` `SeparationCompleted`.<br>• **The edit:** `Views/Employees/Edit.cshtml` lists no terminal status. The server refuses one with the message and a link to the wizard's `Step1` for that employee, and the status stays. Its `else` branch that writes the unchanged status back goes.<br>• **The correction:** a correction that asks for a terminal status is refused at its creation (`EmployeeCorrectionService.CreateRequest`, which today accepts `CurrentStatus` among its fields) and at its approval (`ApplyApproved`, for corrections pending from before this release).<br>• **HR.Core's medical consumers set no terminal status:**<br>&nbsp;&nbsp;– a committee's `MEDICAL_RETIREMENT`: a history row «قرار طبي بالتقاعد — بانتظار إنهاء الخدمة», with no status change; `RETURN_TO_WORK` → `Active` stays (not terminal); `LIMITED_DUTIES` keeps its record;<br>&nbsp;&nbsp;– a single recommendation: a history row «توصية طبية — بانتظار قرار اللجنة», and **no status change at all**, `FitnessForDuty` included (D-TBH-1). Its limited-duties record stays, for TBH-A (wave 2).<br>• **`TerminalStatusSourceTests`** (Roslyn; a text search only if Roslyn cannot):<br>&nbsp;&nbsp;– every call passes a literal source;<br>&nbsp;&nbsp;– `SeparationCompleted` only from `SeparationCompletedConsumer`, and `LegalLifecycle` only from `EmployeeLegalLifecycleService`;<br>&nbsp;&nbsp;– no code outside `EmployeeLifecycleService` assigns `CurrentStatus` a terminal value; a write of a computed value is allowed only in a named list, each entry with its reason (the seeders, `LeaveScheduleReconciler`'s `Active`/`OnLeave`), and the list only shrinks;<br>&nbsp;&nbsp;– with its own negative cases.<br>• **`MapSeparationType`:** `Death` → `Deceased` (the text mapping exists), with a test. The execution to `Deceased` is proved in PLAN-63. |
| P-7 | **Every inbound source opens one Draft (plan §3–§5).**<br>• **`ProcessSeparationRequestHandler`** carries the source (`SourceKind`, `SourceEntityId`, `SourceReference`) into the factory:<br>&nbsp;&nbsp;– **the refusal's kind:** the gate's and the factory's answers gain a kind beside the message (an employee missing, unknown or whose service ended; a legal hold; HR.Core silent; another open record; a contract not his; a type the regime refuses; no regime). The handler judges by the kind, never by the Arabic text; the tests' gate stubs follow;<br>&nbsp;&nbsp;– **the same source again**, checked first (a redelivery, or a concurrent second delivery that meets the index): nothing, and no error. PLAN-60's check (the same employee, date and type, not executed) stays for a source without an id;<br>&nbsp;&nbsp;– **permanent refusals** (an empty employee, one HR.Core does not know, one whose service ended): a warning log and the counter `separation_inbound_rejected` (exported as `separation_inbound_rejected_total{source,reason}`, on a meter `OpenTelemetryExtensions` exports), no exception, no retry;<br>&nbsp;&nbsp;– **refusals a person can fix or that may pass** (HR.Core silent, a legal hold, no classified regime, a type the regime refuses): thrown, as PLAN-60 does, so the request stays in the broker's retry and error path, neither lost nor acted on;<br>&nbsp;&nbsp;– **an open record of the employee:** no second record. The reference is appended to that record's `LaterSourceReferences`, with a warning;<br>&nbsp;&nbsp;– **an inbound Draft** skips the notice check at creation (HR meets it at submission), and its source reference is its evidence.<br>• **`DisciplinaryDismissalSeparationConsumer`** (`HR.Contracts.Infrastructure/Consumers/`), on `IDisciplinaryActionTaken`: `ActionType == "Dismissal"` → a `Disciplinary` Draft, any other type → nothing. The Draft has:<br>&nbsp;&nbsp;– `SourceKind=Compliance`, `SourceEntityId=ActionId`, `SourceReference="DisciplinaryAction:{ActionId}"`;<br>&nbsp;&nbsp;– the effective date `IssuedAt`'s Damascus date;<br>&nbsp;&nbsp;– the message's tenant and source system.<br>• **HR.Contracts' `MedicalDecisionIssuedConsumer`:** `MedicalRef == "MEDICAL_RETIREMENT"` only → a `Medical` Draft (`SourceKind=Health`, `SourceEntityId` = the report's id from `CorrelationId`). Anything else (`LIMITED_DUTIES`) is logged and ignored. `IMedicalRecommendationIssued` opens nothing.<br>• **`LegalJudgmentIssuedConsumer`:** `SourceKind=Judicial`, `SourceEntityId` from `CorrelationId` when it is a GUID, `SourceReference` = `JudgmentRef`. An empty employee is a permanent refusal.<br>• **`ResignationSubmittedConsumer`:** `SourceKind=Ess` (no producer until wave 2, G-SEP-15).<br>• **The finality confirmation** (`SubmitAsync`, `SourceKind=Compliance`): a required text «أقر بأن القرار نهائي — المرجع/التاريخ», of 20 characters or more, stored in `SourceFinalityConfirmation`. Until it, the record shows «تحقق من نهائية القرار». Its chain is the sensitive one.<br>• **The list and the record page** show the source's badge and its link (Compliance's action, HR.Health's report). |
| P-8 | **Payroll: no deactivation on discipline, and the deactivations it made (plan §3).**<br>• **`HandleDisciplinaryActionHandler`** no longer touches `IsActive` or `EffectiveTo`. The deduction for penalty days and the marker adjustment stay. It leaves `PayProfileWritersTests.AllowedWriters`, with PLAN-61's reason (it no longer writes).<br>• **The report and the restore,** in a controller of their own: `Payroll.Web/Controllers/PayrollDisciplinaryDeactivationsController.cs`, route `api/payroll/disciplinary-deactivations`, `[OrgScopeCentralOnly]` with its reason.<br>&nbsp;&nbsp;– **`GET`** (`PayrollApprove`): each employee with a dismissal marker (`DisciplinaryAction-*`), no active pay profile and no end-of-service settlement in Payroll. It lists the profile that closed with the marker (its `EffectiveTo` at the marker's time), the employee, the action's id and the date;<br>&nbsp;&nbsp;– **`POST {profileId}/restore`** (`PayrollApprove`, antiforgery, with an antiforgery GET the approver can reach), with a reason of 20 characters or more;<br>&nbsp;&nbsp;– the restore is refused when the employee has an end-of-service settlement (the separation's Payroll party ran), and while a payroll calculation of the agency is in progress (409);<br>&nbsp;&nbsp;– it makes the profile active again, with a history snapshot (`EmployeePayProfileRules.CreateHistorySnapshot`) and an audit entry (`SecurityAudit`). It is idempotent and never automatic;<br>&nbsp;&nbsp;– its handler is a new named writer in `PayProfileWritersTests`, with its reason;<br>&nbsp;&nbsp;– `PayrollAdminController` stays administrators-only, as PLAN-55 made it.<br>• **`scripts/sep061-disciplinary-profiles.ps1`:**<br>&nbsp;&nbsp;– it lists by default, and restores only with `-Apply -ProfileIds … -Reason …`;<br>&nbsp;&nbsp;– it signs in with a session cookie or a bearer token (the demo's password grant is closed). |
| P-9 | **Compliance: a case's close (plan §4).**<br>• **`LegalCasesController.Close`:**<br>&nbsp;&nbsp;– a case already `Closed` → nothing (no change, no message);<br>&nbsp;&nbsp;– `ILegalJudgmentIssued` is no longer published there: a `LegalCase` has no employee and no outcome, and ER-F (wave 2) links them;<br>&nbsp;&nbsp;– `UpdateStatus` stays as it is.<br>• **`docs/EVENT_PUBLISHER_INVENTORY.md`:** `ILegalJudgmentIssued` has no publisher until ER-F; the contract and its consumer stay. `OutboxPublishOrderingArchitectureTests` stays green.<br>• **A judicial separation stays possible by hand:** type `judicial` with the judgment's reference. |
| P-10 | **Personas and the fixture.**<br>• **`a-leaver-53`** (`hr-employee`, AGENCY-A, HQ, P-3's employee): the law53 leaver template, never separated itself; `scenarios: ["AC-SEP-61"]`.<br>• **`a-disciplined`** (`hr-employee`, AGENCY-A, HQ, P-3's employee with an active, priced profile): AC-SEP-61e's dismissal subject and AC-SEP-61h's restored profile. His profile is active at the end of every test.<br>• **The counts:** `ApprovedRegularPersonas["AGENCY-A"]` 52; `DATA-AUTH` 73; the tests that read `personas.json`. `scripts/acceptance-reset.ps1` before the first start.<br>• **`AcceptanceLeaverFixture.CreateAsync(template, recorder)`** learns the template's regime:<br>&nbsp;&nbsp;– `a-leaver` (law50): unchanged;<br>&nbsp;&nbsp;– `a-leaver-53` (law53): the copy's own active employment record classified `law53`, with its history row, as `AcceptancePayrollRegime` writes law50;<br>&nbsp;&nbsp;– that write is **the fixture's second named SQL allowance** (the first is PLAN-60's helper call), listed in `sep060-validate.ps1` and `sep061-validate.ps1` with its reason: no screen classifies a new employee's regime, and the tenant-wide helper writes law50;<br>&nbsp;&nbsp;– a law53 copy has **no contract**: only law50 test contract types are seeded, and scenario b needs the creation alone.<br>• **The templates are never changed** (AC-SEP-60's `TemplateFingerprintAsync`, and its twin for `a-leaver-53`). |
| P-11 | **AC-SEP-61a..h** (`AcSep61LegalTypesSingleEntryTests`; `[RequiredAcceptance]`; the eight evidence elements; a new copy per scenario; nothing left open; repeatable on one stack).<br>• **a (death):** `a-contracts-maker` creates a `Death` record for a copy, with the certificate's number and date (the effective date) → `Draft` → submitted → an instance of `SEPARATION-APPROVAL`. **Negative:** a death without the number → refused at submission, still `Draft`.<br>• **b (contract_end):** an `a-leaver-53` copy's `EndOfContract` → created, its rule `ApprovedInterim`. **Negative:** an `a-leaver` copy's `EndOfContract` → refused at creation with the regime's message; no record, no transaction; its contract unchanged (`Pending`).<br>• **c (notice):** a resignation effective exactly 30 days ahead (Damascus; the boundary, away from Damascus midnight), with its letter's reference → the standard chain. **Negative:** effective in 5 days without a reason → refused at creation; with a reason of 20 characters or more → the sensitive chain, `compliance` among its steps.<br>• **d (terminal edit):** `central-a` posts `Terminated` on a copy's `Employees/Edit`, from the page's form and token (the list offers none). It is refused with the journey's message and link, and the status is unchanged.<br>• **e (dismissal):**<br>&nbsp;&nbsp;– `a-compliance` creates a `Dismissal` for `a-disciplined`'s employee and submits it; `a-compliance-2`, then `a-management-approver`, approve it in HR.Core's inbox;<br>&nbsp;&nbsp;– within 30 seconds of the approval there is a `Disciplinary` Draft with `SourceKind=Compliance` and its reference;<br>&nbsp;&nbsp;– the pay profile is **unchanged and active** (its row's checksum);<br>&nbsp;&nbsp;– the employee has a line in a payroll calculation of a month of the class's own (an `AC-SEP-61` window in `payroll-months.json`, after `ClassifyRecordsAddedSinceTheSeedAsync`), and that run is cancelled through the API after the check;<br>&nbsp;&nbsp;– **negative:** the same `IDisciplinaryActionTaken` again, with a new message id and the same `ActionId` (a new `AcceptanceMessagingHelper.PublishDisciplinaryActionTakenAsync`, as `PublishEmployeeCreatedAsync` publishes) → no second record;<br>&nbsp;&nbsp;– the Draft is cancelled with a reason at the end.<br>• **f (medical):**<br>&nbsp;&nbsp;– `a-clinician` makes a copy's medical record with its consent (`MedicalRecords/Create`); `a-health` records a committee report `Retirement` → a `Medical` Draft (`SourceKind=Health`), and the employee stays `Active` in HR.Core;<br>&nbsp;&nbsp;– **negative:** `a-clinician`'s single `Retirement` recommendation → no record, the status `Active`; a `LimitedDuties` recommendation (the plan's) and a committee's `LimitedDuties` → no record.<br>• **g (judgment):**<br>&nbsp;&nbsp;– `a-compliance` creates a legal case and closes it → within 30 seconds, no new separation record and the counter's `Judicial` series unchanged (an empty judgment would now be counted); the close posted again → nothing changes;<br>&nbsp;&nbsp;– **negative:** an `ILegalJudgmentIssued` with an empty employee (a new `PublishLegalJudgmentIssuedAsync` of the helper) → no record, and `separation_inbound_rejected_total` rose by one (read inside `hr-contracts-web` with `docker exec`, as `AcWf46VpsChecks.cs` reads one).<br>• **h (deactivations):**<br>&nbsp;&nbsp;– `a-disciplined`'s profile is closed as the old code closed it (the class's second named SQL allowance, beside e's helper call: the profile closed, and a `DisciplinaryAction-*` dismissal marker of its own);<br>&nbsp;&nbsp;– the report (`payroll-approver`) lists it; `payroll-processor`'s restore → 403;<br>&nbsp;&nbsp;– `payroll-approver` restores it with a reason → active, with its history snapshot and its audit; the report no longer lists it;<br>&nbsp;&nbsp;– a test that fails in between restores it in its cleanup;<br>&nbsp;&nbsp;– the migration's half of h is `Sep061MigrationPostgreSqlTests`' (P-5).<br>• **The class leaves** no instance in progress, no open record, no run of its month and no closed profile. |
| P-12 | **What this plan changes for older tests and checks** (each adapted with its meaning kept; a test whose premise flipped changes, with its reason in the report).<br>• **Tests that create or submit separations** (P-3's list) meet the catalog: their regime client gives a regime, their resignations carry the letter's reference, their dates respect the notice, or the test takes a type whose point it is not.<br>• **AC-SEP-60:**<br>&nbsp;&nbsp;– b, d and f approve or execute a record effective today: they move from `Resignation` to `Termination`, which has no notice. A same-day resignation would now need an exception and the sensitive chain, and the type is not their point;<br>&nbsp;&nbsp;– a, c, e, g and `AcSep60OutcomeSweepTests`' i keep `Resignation`, effective 31 days ahead (not 7), with the letter's reference;<br>&nbsp;&nbsp;– h's `Disciplinary` record carries its decision's reference (its point is the sensitive chain).<br>• **AC-INT-37e, AC-S2S-42h and `AcMsg40AtomicPublishingTests`:** the same rules.<br>• **Payroll:** the tests of a dismissal's deactivation flip (`PayrollDisciplinaryNoDeactivationTests` proves the new behaviour); `PayProfileWritersTests` as P-8.<br>• **Compliance:** the close's tests (no publication). **HR.Core:** the lifecycle and medical tests (the source parameter, the new medical effects).<br>• **The guards:** `ServiceRegimePackTests` and `Syr003ServiceRegimeTests` (v2 counts); `Syr009RegimeLifecycleTests` (D-SEP-1 now allows law53's `retirement`: its refusal case takes a type the catalog still refuses, as law50's `contract_end`); `OutboxPublishOrderingArchitectureTests` (the inventory); `sep060-validate.ps1` (the second allowance; its `-SelfTest` still refuses a third); `WriteActionsHaveExplicitPolicyTests`, `OrgScopeCoverageTests`, `HrContractsSeparationPostPoliciesTests`, `PayrollWriteActionsTests` and `InterfaceTextGuardTests` (the new actions and texts).<br>• **The server checks:**<br>&nbsp;&nbsp;– `AcSep60VpsChecks.cs` creates a resignation on the demo: its date (31 days ahead) and evidence follow the catalog;<br>&nbsp;&nbsp;– any count of records it makes meets this plan's cancelled record, so that count is adapted, its meaning kept. |
| P-13 | **CI placement and local testing.**<br>• **`tests/acceptance/ci-scope.json`:** `AcSep61LegalTypesSingleEntryTests` in `prodLike[]` group `main`, `required: true`; `ac-ownership.json`: `AC-SEP-61` (PLAN-61, `provesClaim: true`, its reason).<br>• **The `prodlike` job's limit** by QA-066's rule: the local measurement first, then the PR's first run, about 1.5 times the measured duration.<br>• **The new PostgreSQL classes** carry `Category=Testcontainers`, so that CI's filter runs them.<br>• **Local testing** (the owner's rule of 2026-11-06): only what this plan touches; the full suite runs once in CI.<br>• **A fresh prod-like stack** (`scripts/acceptance-reset.ps1`, then `scripts/acceptance-up.ps1 -Profile ProdLike -UseLocalBaseImages -NoBuild`), under `RUN_ACCEPTANCE=true` and `ACCEPTANCE_REQUIRE_ALL=true`:<br>&nbsp;&nbsp;– the start-up line's `separationRules` count, and the migrations' counts against P-3;<br>&nbsp;&nbsp;– `AcSep61LegalTypesSingleEntryTests`, then **again on the same stack**;<br>&nbsp;&nbsp;– then `AcSep60SeparationGovernanceTests` and **every other class of `main`** on the same stack;<br>&nbsp;&nbsp;– then, each alone: `AcSep60OutcomeSweepTests`, `AcInt37ProductionWiringTests`, `AcMsg40AtomicPublishingTests` and `AcWf46CrossServiceApprovalTests`;<br>&nbsp;&nbsp;– then the `s2s42` group with its overlays and recreated services;<br>&nbsp;&nbsp;– `scripts/acceptance-evidence-summarize.ps1`, then `down -v`.<br>• **`leastpriv`** (two migrations): `AcOps38FirstBootTests` and `AcTen48LeastPrivilegeTests`.<br>• **The lab stack** only if a lab class's code or helper changed. **E2E:** in CI only.<br>• **Then** the seeded counts of `scripts/acceptance-verify.ps1` by psql (`DATA-AUTH` 73, `DATA-SEPARATION` 86). Known local-only failures (`Ac42i` without `kubectl`) are recorded, not chased. |
| P-14 | **Scripts.**<br>• Every new or changed `.ps1` is ASCII-only, 5.1-compatible in syntax, and runs here with `pwsh -NoProfile -File …`.<br>• **`scripts/sep061-validate.ps1`** has a `-SelfTest` with planted defects, as `sep060-validate.ps1` does. It checks at least:<br>&nbsp;&nbsp;– the class required in its group, with `[RequiredAcceptance]`;<br>&nbsp;&nbsp;– the pack is v2 for every regime, every type has its six fields, no `article` is filled while its source has no certified text, and D-SEP-1's values hold;<br>&nbsp;&nbsp;– `TryChangeStatus` has no caller without a source;<br>&nbsp;&nbsp;– `HandleDisciplinaryActionHandler` writes no profile;<br>&nbsp;&nbsp;– `Close` publishes nothing;<br>&nbsp;&nbsp;– the two migrations exist, without a byte order mark, and the data one lifts and restores `FORCE`;<br>&nbsp;&nbsp;– no SQL write in `AcSep61*` or `AcceptanceLeaverFixture` but the named allowances: the fixture's two (PLAN-60's helper call, the law53 classification) and the class's two (the helper before e's calculation, h's legacy deactivation);<br>&nbsp;&nbsp;– the setting `AllowPendingLegalReview` is false in `appsettings.json`.<br>• **`scripts/sep061-disciplinary-profiles.ps1`** (P-8). |
| P-15 | **The documents** (the plan's Deliverables).<br>• `docs/syr/service-regimes.json` (v2) and `docs/SYR_003_SERVICE_REGIMES.md`; `docs/syr/legal-source-binding.md` (the values stand until the official text).<br>• `docs/EMPLOYEE_LIFECYCLE.md`: the terminal statuses' one source.<br>• `docs/FUN_002_EXCEPTION_PATHS.md`: the inbound sources, the permanent refusals and the retried ones, the open record.<br>• `docs/FUN_004_EXCEPTION_PATHS.md`: discipline has no payroll effect outside the separation.<br>• `docs/EVENT_PUBLISHER_INVENTORY.md` and `docs/MESSAGE_EVENT_MATRIX.md`: `ILegalJudgmentIssued` without a publisher; `IDisciplinaryActionTaken` consumed by HR.Contracts.<br>• **The «الحالة» lines:** G-SEP-02's legal part and G-SEP-10 in the separation study; G-ER-02 and G-ER-03 (containment) in the ER study. Each names the plan and its evidence (the folder `AC-SEP-61` of the PR run).<br>• `docs/OPS_VPS_SINGLE_HOST.md`: PLAN-61's section (the release, the migrations, the demo's checks and what they leave, the rollback note, the deactivations listed for the owner). |
| P-16 | **The demo server facts this plan must respect.**<br>• **It runs Production in demo mode** (`Deployment__Mode=demo`). The migrations run there in P8; P0's picture says what they will meet.<br>• **The checks add no user.** They:<br>&nbsp;&nbsp;– read the catalog: `AllowedTypes` for a classified law50 demo employee (seven types, the interim badge, no `contract_end`), and for a law53 one if the demo has one;<br>&nbsp;&nbsp;– refuse, with nothing created: `EndOfContract` for that law50 employee; a resignation 5 days ahead without a reason; a terminal status on `Employees/Edit` (`e2e-delegate-hr`, on an employee with no user in the realm, P0's choice);<br>&nbsp;&nbsp;– draft one Resignation (`e2e-maker-contracts`; the employee active, one active contract, no open record; effective 31 days or more ahead in Damascus; the letter's reference), and cancel it with «PLAN-61 server check»;<br>&nbsp;&nbsp;– list the deactivations (`hradmin`, or a demo payroll approver if DEMO-PAY added one), read-only. The list goes into the final report for the owner, who restores case by case.<br>• **They never:** create a disciplinary action, a legal case or a medical decision there; restore a profile; submit or execute a separation.<br>• **Nothing else moves:** Payroll's checksums, the contracts by status and HR.Core's employees by status stay as in the picture. |
| P-17 | **The demo server** (the GHCR path of `docs/OPS_VPS_SINGLE_HOST.md`).<br>• **When:** after the release branch is pushed (P7), with the running tag on `origin/main` (`git branch -r --contains b48068776b84`).<br>• **Backup first:** `pg_dumpall` under `/opt/hrm/backups/pre-plan61-<utc>/` (700/600), verified as before (every `CREATE DATABASE` statement, `SHA256SUMS`).<br>• **Before the deploy, read-only:** P-16's picture, again if P0 took it.<br>• **The disk:** at least 15 GB free before the pull. Never trim Seq's volume.<br>• **Build** in GitHub Actions: `gh workflow run deploy.yml --ref release/plan-61 -f action=build`, find its run (`gh run list --workflow deploy.yml --limit 1`), and wait in short polls (about 10–14 minutes; «Waiting»). It gives 17 images tagged with the first 12 characters of the branch's head, Trivy-clean and signed. A job red at Trivy has pushed an unsigned image: fix it and build again.<br>• **Deploy:** `scripts/vps/deploy.ps1 -Tag <sha12>`, and again at once if it stops at `keycloak-reconcile`. **Its bootstrap applies the two SEP061 migrations.**<br>• **Right after the deploy:** `Server_services_log_the_repository_legal_pack_fingerprint` (the new pack's SHA on every reader), and the smoke's legal-pack lines.<br>• **Rollback:** `scripts/vps/deploy.ps1 -Rollback` brings back `b48068776b84` from GHCR. It is possible (P-5) unless a `Death` record exists, and not advised: fix forward. `OPS_VPS_SINGLE_HOST.md` says so.<br>• **The demo stays usable** at the end of every turn. If a step fails and cannot be fixed in the turn:<br>&nbsp;&nbsp;– roll back to the previous tag, or fix forward;<br>&nbsp;&nbsp;– restore the backup only if data was damaged;<br>&nbsp;&nbsp;– prove the demo works, and record the downtime. |
| P-18 | **Merge, by you, only after green checks.**<br>1. Push the release branch **once**, in P7, after the local CI steps, the Release build and the pre-push check are green, in the same turn as the pre-push check (Lessons).<br>2. `gh pr create`, then wait («Waiting»), with the server phase (P8) beside it.<br>3. Only when every check is green: `gh pr merge <n> --merge`.<br>4. A red check: fix it on the release branch, run the unit suite and the format check, push that branch only, and wait again. A stage that failed plainly from the environment: `gh run rerun <id> --job <id>` the same day, and record it.<br>5. `main` is strict: if another PR merges first, merge `origin/main` into the release branch and wait for the rerun.<br>**The evidence of record is the PR run's artifact:** link it in the merge note, and commit no evidence. Never push to `main` directly, never force-push. |
| P-19 | **No regression of PLAN-25, PLAN-36..60, FIX-CAREERS-REF, PLAN-66 and PLAN-67.** These stay green:<br>• the hire journey and its saga (`HireWizard`, AC-HCM-25a..h, `Hcm025PanelServerParityTests`, AC-HCM-29), the recruitment journeys and AC-HCM-30/31 with their pages' reference number, the leave and advance requests, the contract lifecycle;<br>• **AC-SEP-60a..i** (adapted as P-12 says), PLAN-46's two owners (`Wf046CardApprovalTests`, `Wf046DisciplinaryApprovalTests`, AC-WF-46 with the orphan class), `AcWf43`, `AcWf44`, `AcWf45`, `AcPol47`, both `AcPol49` classes, both `AcTen48` classes;<br>• `AcIam50`..`AcIam53`, `AcPay54`..`AcPay56`, `AcPay58`, AC-PAY-59, AC-12, AC-21, AC-23, `AcLva57`, `AcUx67`, `AcS2s42`, `AcMsg40`, `AcInt37`, `AcOps38`, `AcOps39`, `AcQa41`;<br>• **every existing payroll result, unit for unit,** but the deactivation this plan removes;<br>• the architecture tests (`WriteActionsHaveExplicitPolicyTests`, `ModuleOverridesAreDeclaredTests`, `GatewayApproverReachTests`, `GatewayAuditorReachTests`, `OrgScopeCoverageTests`, `InterfaceTextGuardTests`, `GuardSelfTests`, `PayrollWriteActionsTests`, `PayProfileWritersTests`, `HrContractsSeparationPostPoliciesTests`), `OutboxPublishOrderingArchitectureTests`, `Rel004CompatibilityTests`, `ProductionWiringMatrixTests`, `CiStepsParityTests`;<br>• the validate scripts `sep060`, `pay059`, `pay058`, `lva057`, `pay056`, `pay055`, `pay054`, `iam053`, `iam052`, `iam051`, `iam050`, `ux067`, `syr001` and `syr003`; `scripts/vps/lint-compose.ps1` (both chains); `scripts/int037-wiring-check.ps1`. `pol049-validate.ps1` and `acceptance-baseline-validate.ps1` are red on `main` already: record their state before and after. |

## Scope boundaries

**Out of scope** (from the plan):
- **PLAN-37:** shipping the pack with HR.Contracts and HR.Movements, and HR.Core's address and scope (done; this plan only reads it).
- **ER-A (wave 2):** the disciplinary decision's state machine, its finality and its authority (G-ER-01).
- **ER-F (wave 2):** linking a case to an employee and a judgment with an employment effect.
- **ER-B (wave 2):** the penalty ladder and its pay effects (G-ER-04).
- **Wave 2 (SEP-G, G-SEP-15):** the resignation from ESS, the transfer to another body, the automatic retirement at age.
- **TBH-A (wave 2):** the governance of the medical decision itself, and what «limited duties» opens.
- **PLAN-62:** the truth of the parties' acknowledgements, and the clearance.
- **PLAN-63:** cancelling after execution, the compensation, vacating the position, re-employment (`Rehire`), and the execution to `Deceased`.
- **PLAN-64:** the settlement's formula by type and regime.
- **`SYD-001`:** certifying the legal articles (the owner's decision, outside the code).

**Never commit:**
- the owner's local edits (`global.json`, `tmp-vendors.html`) — check `git diff --cached --name-only` before every commit;
- `scripts/__pycache__/*`, `docs/thesis_diagrams/source/.$*`, or anything under `artifacts/`;
- another task's untracked prompt file, or a helper of the local image builds;
- test-rewritten `testdata/*/out/*.json`, or evidence from a local run;
- a screenshot or any other image;
- any secret, token or password (templates keep their placeholders, `__SVC_SECRET__` or `${…}`), or a literal gitleaks would read as one.

**Never:**
- push to `main` or force-push, or rewrite a branch's history after it was pushed;
- merge with a pending or red check;
- touch the side PRs (#40, #42), Dependabot's PRs, the owner's branch `ops/ghcr-release-images`, its worktree, or their branches;
- disable host-key checking;
- widen a policy, a scope or a role to make a page or a test work; relax the catalog, the notice, the evidence, the finality or the source rule to get green;
- invent an article number or a legal source, or mark a rule `Certified`;
- set a terminal status anywhere but `SeparationCompletedConsumer`, or let a disciplinary event touch a pay profile;
- restore a profile automatically, or on the demo;
- write SQL to a separation's status, items, decision, approval or source in a test — the migrations' tests plant their own data on their own database; this plan's acceptance code writes SQL only through its named allowances (P-10, P-11);
- add a row to any ceiling list: they only shrink;
- add users to the demo's realm, or create a disciplinary action, a legal case or a medical decision there, or submit or execute a separation there;
- touch another project's Docker images, containers or volumes, or the owner's dev containers;
- print a password, or rotate a secret that exists on the server;
- weaken a guard, lower a coverage floor, delete a CI step, exclude a class, or mark a class not required to get green;
- leave the demo server down at the end of a turn.

## Stop (record `BLOCKED:` and end the turn) if

- **A precondition fails** (port 22 at P0 excepted: Preconditions 4).
- **PLAN-37's pack or HR.Core's address is missing from the built `hr-contracts-web`** (P-3, plan 0.3).
- **A data change of a migration cannot be proved as the migrator** under forced row security.
- **An existing payroll result would change** beyond the removed deactivation, and the cause cannot be removed without changing the plan's design.
- **AC-HCM-25's assertions, `Hcm025PanelServerParityTests` or AC-SEP-60's meaning** would need to change.
- **No seeded employee fits `a-disciplined`** (an active, priced profile no one else uses), or no month is free for AC-SEP-61e.
- **The payroll classes meet the interim gate's message** because STR-002's exceptions expired (after 2027-01-31): the owner renews them.
- **12 GB free for an image build cannot be reached** without touching other projects, **or a port the tests read is held** by something else (P-2).
- **The server's free space is under 15 GB** before the pull.
- **Port 22 is still blocked when P8 starts:** one line asking the owner to restore it.
- **A server deploy fails,** and neither the rollback nor the restore brings the demo back.

---

## P0 — Timing, keep-awake, preconditions, baseline

1. Write the `Started (UTC)` line (see «Timing»). Start the keep-awake process (P-2). Check the Preconditions.
2. `git switch -c feature/plan-61-sep-legal-types-single-entry origin/main`. Bring in the two merge notes, and commit this prompt file (P-1).
3. **The plan's baseline** into `reports/plan61-baseline.md` (P-3), and the demo's picture (P-16).
4. If port 22 is blocked, record it, and take the demo's picture at the start of P8.

Commit: `chore(sep061): baseline — the pack's rules, the paths that set a terminal status, the inbound sources, the empty-employee records and the disciplinary deactivations, the demo's picture`.

## P1 — The catalog, the record's source and evidence, the migrations (plan §1; P-4, P-5)

- **The pack v2 and its reader; `Death`; `SeparationTypeCatalog` and its three checks; the setting; the routing; the types endpoint; the screens** (P-4).
- **The record's fields, the index, the two migrations, the rollback reading** (P-5).
- **Tests:**
  - `Sep061TypeCatalogTests` (v1 and v2, the notice in Damascus, the evidence, `PendingLegalReview` with the setting off and on, the fail-closed answer); `ServiceRegimePackTests` and `Syr003ServiceRegimeTests`;
  - with `RUN_TESTCONTAINERS=true`: `Sep061MigrationPostgreSqlTests` and `Sep061RollbackReadingTests`;
  - `dotnet ef migrations has-pending-model-changes -p src/Services/HRContracts/HR.Contracts.Infrastructure -s src/Services/HRContracts/HR.Contracts.Web` clean;
  - P-3's filters, and the tests that meet the catalog adapted (P-12).

Commit: `feat(sep061): the separation types catalog per regime with death, checked at creation, submission and execution; the record's source and evidence; the SEP061 migrations under forced row security`.

## P2 — The single entry to terminal statuses (plan §2, P-6)

- **`StatusChangeSource`, the required parameter and its rules; the edit and its page; the correction; the legal lifecycle; HR.Core's two medical consumers; `MapSeparationType`'s death.**
- **Tests:** `Sep061StatusSourceTests` (every source × every target); `TerminalStatusSourceTests` with its negative cases; `EmployeeLifecycleServiceTests`, `Data002EmployeeLifecycleTests` and the medical consumers' tests, adapted.

Commit: `feat(sep061): terminal statuses come from the separation journey only — the status source on every call, the employee edit and the correction refuse them, and HR.Health's events set none`.

## P3 — The inbound sources, Payroll and Compliance (plan §3–§5; P-7, P-8, P-9)

- **The inbound handler and its refusals; the dismissal's consumer; the medical, judicial and resignation consumers; the finality confirmation; the badges** (P-7).
- **Payroll's handler; the report and the restore; the script** (P-8). **The close's guard and the inventory** (P-9).
- **Tests:**
  - `Sep061InboundMappingTests` (medical, disciplinary, an empty judgment, an open record, the permanent and the retried refusals);
  - with `RUN_TESTCONTAINERS=true`: `Sep061InboundSeparationPostgresTests` (the source's index under two concurrent deliveries of one event);
  - `PayrollDisciplinaryNoDeactivationTests`, and the restore's own tests (the reason, the settlement's refusal, the 409, the snapshot, the audit, the idempotence);
  - `PayProfileWritersTests`, `PayrollWriteActionsTests`, `OutboxPublishOrderingArchitectureTests`; the Compliance close's tests;
  - `WriteActionsHaveExplicitPolicyTests`, `OrgScopeCoverageTests`, `InterfaceTextGuardTests`; P-3's filters again, with and without `RUN_TESTCONTAINERS=true`.

Commit: `feat(sep061): every inbound source opens one Draft — a dismissal from Compliance, a medical committee's retirement, a resignation; a case's close publishes nothing; Payroll stops deactivating on discipline and lists what it deactivated`.

## P4 — Acceptance, the older classes, CI, the scripts (P-10, P-11, P-12, P-13, P-14)

1. **The personas `a-leaver-53` and `a-disciplined`** and their counts; **the fixture's law53 copies**; **`AcSep61LegalTypesSingleEntryTests`**; the `AC-SEP-61` window in `payroll-months.json` (`pay059-validate.ps1` and `Pay059PayrollMonthsRegistryTests` green).
2. **The older classes** P-12 names.
3. **CI scope:** the class in its group, `ac-ownership.json`, the `prodlike` job's first limit from the local measurement (P5).
4. **`scripts/sep061-validate.ps1`** with its `-SelfTest`, **`scripts/sep061-disciplinary-profiles.ps1`**, and `sep060-validate.ps1`'s second allowance.

Commit: `test(sep061): AC-SEP-61a..h with the law53 and dismissal personas; the older classes on the catalog; CI placement; sep061-validate and the disciplinary profiles script`.

## P5 — Acceptance on the local stacks, then the independent review (P-13)

1. **Images and stacks.** Check the disk and the memory (P-2). Build the images, one service at a time, and the migrator. Record each stack's time to ready, and the migrations' run.
2. **The prod-like stack:** P-13's order. Record each scenario's people, ids, references and times; the calculation's month and its run's cancellation; the counter's value before and after g.
3. **leastpriv,** and the lab stack if P-13 asks.
4. `scripts/sep061-validate.ps1` (and `-SelfTest`), `scripts/sep060-validate.ps1` (and `-SelfTest`), `scripts/sep061-disciplinary-profiles.ps1` on the local stack, the seeded counts by psql, `down -v`, and the committed evidence restored.
5. **The full Testcontainers step on the host,** with CI's filter.
6. **Independent review** (one fresh subagent), before the push, so that the server's images carry its fixes. It reads this prompt, the plan and the diff, and hunts for:
   - **the catalog:** a path that creates, edits, submits or executes a record without the catalog's check; a type allowed that D-SEP-1 does not list; an invented article or source; a notice judged in UTC; an evidence rule skipped; a fail-open answer when HR.Core is silent;
   - **the single entry:** a terminal status set outside `SeparationCompletedConsumer`, by any path (a call, a direct write, a correction's override); a medical event that changes a status to a terminal one, or a single recommendation that changes any;
   - **the inbound path:** a source that can open two records; a retryable refusal swallowed; a permanent refusal retried forever; an open record overwritten;
   - **payroll:** a disciplinary event that still writes a profile; a restore without its reason, snapshot or audit, by the wrong role, after a settlement, or during a calculation;
   - **who may act:** a new action without its explicit policy, stance or antiforgery check;
   - **the migrations:** a statement that matches nothing as the migrator, `FORCE` left lifted, something the previous tag cannot run beside (P-5);
   - **the tests:** one changed to pass rather than to keep its meaning (AC-SEP-60, the older classes, the server checks); a SQL write beyond the two allowances;
   - **isolation:** an acceptance class that leaves an instance in progress, an open record, a run of its month, a closed profile, or a change to a template;
   - a deviation that defers part of the plan, or a part skipped or listed to save time.

   Use a refuter only for high findings. Fix what survives, with tests, and rerun only the classes the fixes touch.

Commit: `test(sep061): AC-SEP-61a..h pass on the prod-like stack, twice, with the main group after them; review fixes`.

## P6 — The documents, `main` (P-15)

1. **The documents** P-15 lists, and the final report's draft up to the server's section, so that the local gates run on the documents too.
2. **`main`:** if `origin/main` moved (DEMO-PAY or CANDIDATE-NOTIFY may have merged), merge it (never rebase), keeping both sides in the shared list files (personas, the months registry, `ci-scope.json`, the demo users). If another task added migrations to `ContractsDbContext` or `PayrollDbContext`, rebuild and recheck the model. Rerun the unit, architecture and integration tests and the acceptance classes the merge touched. Record what the merged change means for P8.

Commit: `docs(sep061): the lifecycle's one terminal source, the inbound paths, discipline without payroll effects, the catalog; G-SEP-02, G-SEP-10, G-ER-02 and G-ER-03's status` (and, only if the merge needed fixes, `fix(sep061): main merged, conflicts resolved`).

## P7 — Local gates, the release branch, the PR (P-18)

1. **Local gates, before any push:**
   - the full Testcontainers step on the host, with CI's filter (P5's, if nothing it builds or tests changed since; otherwise again);
   - `dotnet build HRManagement.slnx -c Release -warnaserror` (Lessons);
   - the local CI steps (P-2) on HEAD;
   - then `pwsh -NoProfile -File scripts/plan035-prepush.ps1`.

   All must be green, with every step not run named.
2. **In the same turn as the pre-push check:**
   1. Merge the feature branch into a new `release/plan-61` from `main` (`--no-ff`).
   2. Write `reports/plan61-pr.md` (short), and commit it before the pre-push check compares HEAD (Lessons).
   3. `git push -u origin release/plan-61`
   4. `gh pr create --base main --head release/plan-61 --title "PLAN-61: one catalog of separation types per regime, and one entry to ending a service" --body-file reports/plan61-pr.md`
3. **Start waiting** for the checks («Waiting»), and begin P8 beside them: alternate short waits on the PR's checks and on the server's work. A red check is read and fixed at once (P-18).

## P8 — The demo server (P-16, P-17), beside the PR's checks

Record every server change and its undo command **as you make it**.

1. Check SSH and P-17's condition.
2. Take the backup, then **verify** it. Take the read-only picture (P-16) again, and compare it with P0's.
3. **The GHCR build of `release/plan-61`, then the deploy** (P-17). Record the build's run id and duration, the deploy's stretches (the bootstrap's migrations apart), the downtime, and the time to all healthy.
4. **Then check**, with evidence in `artifacts/plan61/vps/` (summarised in the final report, never in `acceptance-evidence/`). Run the server suites with nothing heavy beside them. The new checks go in a file `AcSep61VpsChecks.cs` (the partial class `AcOps36VpsBootTests`, tests `AC_SEP_61_vps_…`), and leave nothing open.
   1. **The release:** the running tag, everything healthy, both SEP061 migrations in hr_contracts_db's history, no migration pending; `Server_services_log_the_repository_legal_pack_fingerprint` right away, with the new SHA and the v2 `separationRules` count.
   2. **The migrations' data:** the empty-employee records as P0 predicted (expect none to cancel); the new columns and the source index; `FORCE` back on.
   3. **The catalog and the refusals** (P-16): the types read; the three refusals, with nothing created.
   4. **One Resignation drafted and cancelled** (P-16); nothing left open.
   5. **The deactivations listed,** read-only, into the final report.
   6. **Nothing else moved:** Payroll's checksums, the contracts by status and HR.Core's employees by status as in the picture.
   7. **Everyone else is unchanged:**
      - the PLAN-36..60 and FIX-CAREERS-REF server checks pass, class by class, with the browser tours one at a time (Lessons), and with `AcSep60VpsChecks.cs` adapted (P-12);
      - DEMO-PAY's and CANDIDATE-NOTIFY's checks too, if they merged;
      - `scripts/vps/smoke.ps1 -RequireIntegrationWiring` is green; `AcOps36VpsBootTests` (36j excepted) and `AcInt37VpsServerTests` pass;
      - the checks that flicker from this machine are rerun alone.
5. **If anything fails and cannot be fixed in the turn:** roll back or fix forward as P-17 says, prove the demo works, and record it.

Commit (pushed to the release branch): `test(sep061): the demo server on this release — the catalog served, a wrong type and a terminal edit refused, a resignation drafted and cancelled, the deactivations listed; PLAN-36..60 server checks still green`.

## P9 — The final report, the merge (by you), the merge note

1. **`reports/plan61-final-report.md`** (English), with these sections:
   1. Summary per phase.
   2. Commits.
   3. **Decisions applied and deviations:** each item of «Where this prompt departs», with its outcome, and anything else. No deviation defers part of the plan.
   4. **The catalog:** the pack's v2 by regime; the three checks and their messages; the routing; the screens.
   5. **The single entry:** the sources, the callers, the direct writes, the architecture test, the medical effects before and after.
   6. **The inbound sources:** each consumer's mapping; the refusals, permanent and retried; the open record; the index under concurrency.
   7. **Discipline and payroll:** the deactivation removed; the report and the restore; the profiles listed on the stack and on the demo (for the owner).
   8. **The judgment:** the close, the inventory, the counter.
   9. **AC-SEP-61a..h:** each scenario with its people, its calls and what it proved; both runs on one stack; the main group after it.
   10. The existing tests and checks that changed, each with the meaning it keeps.
   11. The guards and their own negative tests.
   12. Unit, architecture, integration and acceptance results; the PR run's artifact link as the evidence of record.
   13. **The server:** before and after, changes and their undo, the backup location, the migrations' result, the rollback note.
   14. **Changes for operators and API clients:** the type lists by regime, the evidence fields, the notice exception, the edit page's statuses, the corrections, the inbound Drafts and their badges, the payroll report and restore.
   15. Items that other plans own (Scope boundaries), and defects for later plans.
   16. **Timing:**
       - total wall-clock;
       - active time, waiting for CI, and every stop with its cause;
       - the build, migration, acceptance and deploy times; each run of AC-SEP-61;
       - Actions minutes;
       - the output of `pwsh -NoProfile -File scripts/plan-timing.ps1 -From 25 -To 67`.
   17. **A readiness note** for PLAN-62 (the parties' truth), PLAN-63 (the execution to `Deceased`, `Rehire`, the compensation), PLAN-64 (the settlement by type and regime, the law53 copies' contracts) and PLAN-65 (the rerun of wave 1). It covers the fixture's two templates, `a-disciplined`, the source fields and the catalog's hooks.

   Commit it on the release branch with the documents' last changes. A commit that leaves the code tree unchanged reuses the PR's green run.
2. **The merge (P-18), when every check is green:** `gh pr merge <n> --merge`.
3. **Then:**
   - `git switch main; git pull --ff-only`, and verify that `main` = `origin/main`;
   - record the PR link, each check result, the merge commit and the post-merge run in `reports/plan61-progress.md`, stamped `Merged by agent on owner instruction (UTC): <timestamp>`;
   - commit that note on a local branch `docs/plan-61-merge-note`, as the plans before did, so the next plan brings it in. **Do not open a second PR for it;**
   - stop the keep-awake process by its PID (P-2).

## Definition of done

- **No path in the code sets a terminal status but `SeparationCompletedConsumer`,** and no disciplinary event touches a pay profile: when a service ends, Payroll's party of the separation ends the pay.
- **Every inbound source creates one `Draft`** that goes through the approval; a source never opens two.
- **The types are checked at creation from the v2 catalog,** at submission with their evidence, and at execution again. `death` is supported from creation to the mapping to `Deceased` (its completion is PLAN-63's proof).
- **AC-SEP-61a..h = Pass** under `ACCEPTANCE_REQUIRE_ALL=true`:
  - locally twice on one stack, with the `main` group passing after them;
  - on the PR run, required, its folder `AC-SEP-61` with the eight elements of each scenario.
- **The migrations are proved as the migrator,** and on the demo they did what P0 predicted.
- **The «الحالة» lines** of G-SEP-02 (its legal part), G-SEP-10, G-ER-02 and G-ER-03 name the plan and its evidence.
- **Every existing payroll result is unchanged** but the removed deactivation, and the older classes keep their meaning (P-19).
- **Nothing in the plan was deferred to save time;** the deviations are those of «Where this prompt departs», each with its reason.
- **The server** runs this code. Its catalog answers, a wrong type and a terminal edit are refused, a resignation was drafted and cancelled, and nothing else moved. The deactivations are listed for the owner.
- **The merge** is done by you, through a PR, after green checks.

Then reply with a short summary in Arabic:
- the types each regime now allows, and what a user sees at creation (the notice, the evidence, the interim badge);
- that only the separation journey ends a service now, and what the edit page, the corrections and the medical events do instead;
- what happens to a dismissal, a medical committee's retirement and a case's close;
- the profiles Payroll had deactivated before (on the demo), and how the approver restores one;
- AC-SEP-61's result, and what the demo's checks left there;
- the deviations in plain words (the two personas, the inbound refusals, the payroll controller, the single recommendation, AC-SEP-60's types, the demo's limits);
- how long the plan took, how long it waited for CI, and every stop with its cause;
- the PR link;
- the path of the final report.
