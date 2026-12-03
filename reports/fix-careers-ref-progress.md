Started (UTC): 2026-11-28T15:26:09Z

# FIX-CAREERS-REF — progress

Prompt: `docs/acceptance-plans/execution/FIX-CAREERS-REF-AGENT-PROMPT.md`. Branch `fix/careers-reference-number` from
`origin/main` (`753c1ef3`), in the main folder `/home/omar/HRManagement`.

## F0 — Preconditions and the proof of the cause

- No other session running (`list_sessions`: every session `isRunning: false`; PLAN-60's PR #61 merged).
- `git fetch origin`: `origin/main` = `753c1ef3` (PLAN-60's merge). Tree clean; `global.json` tracked and unchanged,
  no `tmp-vendors.html`. The merge-note branch `docs/plan-60-merge-note` (`4c96ae42`) left untouched (F-1).
- `ssh -o BatchMode=yes hrm-vps whoami` → `hrm`; host key ED25519 `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto` (matches).
- `gh auth status`: `omardefdev` active, scopes `repo`, `workflow`.
- Keep-awake: `systemd-inhibit --what=idle:sleep --who=fix-careers-ref … sleep 86400`, PID 258948 (stop: `kill 258948`).
- Local disk 22 GB free; 15 GB RAM; 8 CPUs, load 2.3.

- **Lab stack (F0)** from the local images of PLAN-60's tree (`acceptance-up.ps1 -NoBuild -RequireCleanBaseline`; the gateway
  filter is unchanged since PLAN-42's `4cb066f8`, so these images carry the defect): 15:31:18Z → 15:46:23Z (905 s; the load reached
  22 on 8 CPUs during its start, Keycloak's user sync took about 9 min of it). Brought down with its volumes (`acceptance-reset.ps1`,
  7 s); no committed evidence rewritten.
- **Reproduced through the gateway** (`curl` with a cookie jar, as a browser; values never printed; output in
  `artifacts/fix-careers-ref/repro-before.txt`):
  - `POST /careers/apply` on the seeded posting `…0513` → `302 Location: /careers/submitted` with
    `Set-Cookie: .AspNetCore.Mvc.CookieTempDataProvider=…; path=/careers; samesite=lax; httponly` — the cookie is written, reaches the
    browser, and its path shows HR.Core's path base on the careers route is `/careers`;
  - `GET /careers/submitted`: the browser sends `.AspNetCore.Antiforgery.HRM-HR-Core-Web` and `.AspNetCore.Mvc.CookieTempDataProvider`;
    the page's badge holds **0 characters**;
  - what HR.Core receives: HR.Core answers 403 to a direct call (it requires the gateway's proof), so the gateway's own filter, as
    built from `main` (`HRManagement.ServiceDefaults.dll` of the PLAN-60 build), was run on those two names: careers route →
    `.AspNetCore.Antiforgery.HRM-HR-Core-Web=<a>` only; a staff route → both. **The cause is the one the prompt names.**
  - the duplicate apply → `302 /careers/{posting}` with a new flash cookie; the page shows no refusal. An unknown posting →
    `302 /careers/index`; no refusal shown.
- **The demo, read-only** (`artifacts/fix-careers-ref/demo-before.txt`): a token from `/careers/track`, an apply to an unknown posting
  id (refused before any write) → `302 /careers/index` with the flash cookie (`path=/careers`); the landing page shows no
  «الإعلان غير متاح للتقديم»; a direct visit to `/careers/submitted` shows the empty badge.
- One more effect found while reading: `Views/PublicCareers/Competition.cshtml` prints `TempData["Error"]` itself and its layout
  `_PublicLayout` prints it too, so once the flash crosses, a competition refusal would show twice. F1 removes the view's copy.
- Finished F0 (UTC): 2026-11-28T15:49:30Z

## F1 — The fix and its tests

- **The gateway** (`GatewayUpstreamCookieForwarding.BuildUpstreamCookieHeader`): the flash cookie's exact name now passes on every
  route, the careers route included; `careers_session` still on the careers route only; every other cookie dropped. The transform is
  unchanged (it still removes `Authorization` on the careers route); its comment says why the flash cookie may cross.
- **The confirmation page** (`PublicCareersController.Submitted`, `Views/PublicCareers/Submitted.cshtml`): the badge holds the
  number read once from the flash; without one, no badge but «لا يمكن عرض الرقم المرجعي مرة أخرى», the number is shown once, the
  agency's recruitment office can help, and — only when `Notifications:Candidate:Provider` is not `None` (read through
  `[FromServices] IOptions<CandidateNotificationOptions>`, so the controller's constructor and its tests are untouched) — a consenting
  candidate also receives the number by message. Both apply paths redirect to the same page with no route value.
- **The competition page:** its own `TempData["Error"]` alert removed (the layout shows the refusal once).
- **Tests:** `GatewayUpstreamCookieForwardingTests` (the pinned careers drop test changed: the flash's exact name left its list, its
  near-names `x.AspNetCore.Mvc.CookieTempDataProvider`, `.AspNetCore.Mvc.CookieTempData`, `…ProviderC1`, lower case joined it; new:
  the careers route keeps the three names, the staff routes forward what they did, the transform carries the flash to HR.Core with
  no `Authorization` from a signed-in staff browser or a client Bearer); `FixCareersRefConfirmationPageTests` (the posting apply
  hands the number through the flash only, never the URL; the page's flag for each provider value); `Hcm031IntakeTests` (the
  competition apply likewise); `Ux067PortalRoutingTests` (HR.Core in process: the page renders the number from a flash cookie the
  gateway filter forwards and ends it, `path=/careers`; without it, no badge and the message; a refusal in the flash shown once).
- Debug build `-warnaserror` 484 s, 0 warnings; Release build `-warnaserror` 484 s, 0 warnings.
- Gateway, careers and competition unit tests 884/884; the portal's in-process tests 12/12; the architecture tests 444/444
  (`InterfaceTextGuardTests` among them); the whole unit suite **7,493/7,493** (653 s; its rewritten `testdata/*/out` restored);
  `dotnet format --verify-no-changes` on the changed files: clean (310 s). Gitleaks (pinned image, `--no-git`) on the changed files:
  no leaks.
- Finished F1 (UTC): 2026-11-28T16:19:00Z

## F2 — Acceptance on the local stacks

- **Images** (`artifacts/fix-careers-ref/tools/build-images-sequential.ps1`, one at a time, local base images): `hr-gateway` from
  `f5cd7209` in 65 s; `hr-core-web` failed once at Docker Hub (`docker/dockerfile:1.4` metadata, TLS handshake timeout — transient),
  then 170 s. Only these two images were rebuilt: the change is in the gateway's filter (`HRManagement.ServiceDefaults`, which every
  image carries but only the gateway's transform runs) and in HR.Core's controller and views; the other 15 images are PLAN-60's
  (`92f0c997`/`46314a05`), as PLAN-60 itself ran. Labels `f5cd7209…-dirty` (the acceptance tests were not yet committed; no image
  embeds them). The old images stay as the `hrm-leastpriv-*` tags.
- **The independent review** (one fresh subagent, the diff against the prompt, read only): nothing blocking. No other cookie or
  credential crosses on the careers route; the staff routes unchanged; the number in no URL, log or evidence name; no test proves the
  page by SQL. Taken: the ADR S2S-042 line that still said the flash stays dropped on the careers route; the stale comment of
  `CandidatePortalController`; a 429 retry in AC-31's form posts (the portal's 30-per-minute window); the closed-competition refusal
  checked on its own page; no badge value in an assertion message (`Assert.True(… is null, msg)` instead of `Assert.Null`); the
  server check counts the visitor's own rows (by its test national id's hash) instead of every tenant's; a tautological assert
  removed; the no-number heading made neutral («لا يوجد رقم مرجعي لعرضه», not «… مرة أخرى» to a visitor who never applied).
  Left: the server check reads the provider from the container's environment only (the demo sets it there or not at all).
- **Lab stack** (`acceptance-up.ps1 -NoBuild -RequireCleanBaseline`, 16:26:25Z → 16:41:59Z, 934 s). **Deviation:** started at a
  one-minute load of 13 on 8 CPUs (the image builds had just ended; nothing heavy beside it); it came up at the first attempt.
  - The reproduction again (`repro-after.txt`, pages decoded): the badge shows a 15-character number; the duplicate's landing page
    and the unknown posting's each show their refusal once. (The F0 script's own greps had missed Arabic text, which Razor
    HTML-encodes; the F0 pages, decoded, show an empty badge and no alert at all — the F0 record stands.)
  - `AcHcm30CandidateExperienceTests` **9/9**, `AcHcm31CompetitionTests` **2/2** (31a with its public apply, duplicate and closed
    refusals; 31b–g 3 min), `AcHcm22RecruitmentWorkflowsUiTests` **5/5** (16:42:43Z → about 16:50Z, one run); the lab journey
    `RecruitmentToHireJourneyE2ETests` **1/1** (12 s). Evidence under `artifacts/fix-careers-ref/runs/`; no committed evidence rewritten.
  - Brought down with its volumes (16:51:10Z).
- `hr-core-web` rebuilt from the tree with the review's heading and comment (191 s); the lab image it replaced removed by id. The unit
  project rebuilt (344 s): the gateway and confirmation-page unit tests 41/41; the portal's in-process tests 7/7.
- **Prod-like stack** (`acceptance-up.ps1 -Profile ProdLike -NoBuild -RequireCleanBaseline`, started 17:04:34Z after waiting 50 s for
  the load to fall under 8, ready 17:19:37Z, 903 s; `hr-core-web` with `NationalScope__IsLabScale=false`):
  `RecruitmentToHireJourneyProdLikeE2ETests` **1/1** (35 s: the number read from the confirmation page, checked against the citizen
  row, then used for the portal sign-in); `AcUx67ReadableInterfaceTests.Ac67d_…` (the portal check) **1/1** (10 s). The reproduction
  on it (`repro-prodlike.txt`): a 15-character number in the badge; the duplicate and unknown-posting refusals shown once each; a
  direct visit shows no badge, says so, and (FileDrop on this stack) promises the message. Brought down with its volumes (17:21:35Z).
- Committed: `810b9e38` (the review's source and document points), `21ffa0fe` (AC-HCM-30, AC-HCM-31, both journeys and
  `CareersConfirmationPage`). Gitleaks on the changed files before them: no leaks.
- Finished F2 (UTC): 2026-11-28T17:24:30Z

- Note: F2's `Finished` stamp above (17:24:30Z) was written about a minute ahead of the real end (the Testcontainers step started
  17:23:25Z); it is left as written.

## F3 — The PR

- **Testcontainers** (CI's filter `Category=Testcontainers&Category!=ObjectStorage`, `RUN_TESTCONTAINERS=true`, `--blame-hang-timeout
  15m`, Debug build of HEAD — **deviation:** CI runs it on the Release build; the Release build itself ran in the CI steps below):
  17:23:25Z → 17:38:58Z (933 s): **344 passed, 1 skipped** (`Ops038BootstrapIdempotencyTests`, as in PLAN-60).
- **Local CI steps** in a fresh clone of `b4806877` (`/home/omar/fixref-ci-clone`, compiler servers off; `run-steps.sh --all`,
  17:39:16Z → 18:25:39Z, 46 min): **87 passed, 0 failed, 5 not run and named** (Integration tests (Testcontainers): run natively above;
  Coverage gate, Install ReportGenerator, Generate coverage report: they follow it; Verify Docker builds: images built here one at a
  time). Release `Build` 480 s; unit 7,493, architecture 444, integration (in-memory) 691 passed and 4 skipped.
- `plan035-prepush.ps1` (73 s): gitleaks, actionlint, cilocal, forbidden, nonprod, signatures — PASS.
- Pushed `fix/careers-reference-number` (`b4806877`) 18:27:56Z; **PR #62** opened 18:28:14Z
  (https://github.com/omardefdev/HRManagement/pull/62). The owner turned Auto-fix on for it.
- Finished F3 (UTC): 2026-11-28T18:28:14Z

## F4 — The demo server

- Running tag `8e022f910a36` (PLAN-60's release); the server 39 G free (≥ 15).
- **Backup** 18:31:49Z: `/opt/hrm/backups/pre-fix-careers-ref-20261128T183149Z` (700/600): `pg_dumpall.sql` 71,071,465 bytes,
  17 `CREATE DATABASE`, `env.backup`, `SHA256SUMS` verified.
- **The new server check on the old tag** (it writes nothing): **failed as it should** — the landing page had no
  «الإعلان غير متاح للتقديم».
- **GHCR build** (run 46176211001, `action=build`, 18:30:18Z → 18:40:15Z, 9 min 57 s): 17 of 17 images, tag `b48068776b84`. The first
  dispatch met a TLS handshake timeout to the GitHub API and was sent again (one run only).
- **Deploy** `scripts/vps/deploy.ps1 -Tag b48068776b84` (18:42:55Z → 18:54:43Z, first attempt, record 598 s): scp 14 s, pull 252,
  up 236, bootstrap 86 (no migration), Keycloak reconcile 31, healthy 19; smoke 50 pass, 0 fail, 1 warn (the client-side port
  probe). The restart window (up, bootstrap, healthy) was about 6 minutes, as every release deploy; the demo was never left down.
- **Checks** (each with `--blame-hang-timeout 20m`, one at a time):
  - `AC_CAREERS_REF_vps_…` **Pass** (210 s): the apply to an unknown posting → `302 /careers/index` with the flash cookie
    (`path=/careers`); the landing page shows the refusal, the next visit does not; `/careers/submitted` without a number: no badge,
    says so, no message promised (`Notifications__Candidate__Provider` not set → None); citizen applications 53 before and after,
    none with the visitor's test id. The read-only script on the demo agrees (`demo-after.txt`).
  - `AC_OPS_36a`..`k` (36j excepted) and `AC_UX_67_vps_the_portal_is_styled_at_careers…`, 18:59:39Z → 19:26:21Z: 9 of 11 passed;
    `36e` failed on a client-side TLS read (this machine's link dropped TLS handshakes all afternoon, GitHub's too) and the UX-67
    portal check timed out loading `/ui/hr-core/`. Rerun alone on 2026-12-02: 36e Pass (224 s); UX-67 `ERR_NETWORK_CHANGED` (the
    owner's `hrm-keycloak` container still restarts every minute), then Pass (54 s). **11 of 11.**
  - `scripts/vps/smoke.ps1 -RequireIntegrationWiring` (2026-12-02 20:22Z, 57 s): 50 pass, 0 fail, 1 warn (the same probe).
  - The committed evidence the server checks rewrote (`acceptance-evidence/AC-OPS-36/`) restored with git each time.
- **Stood still** from 2026-11-28 ~19:26Z (the end of the first chain, while the turn waited on it) to 2026-12-02 20:12Z, about
  4 days 0 h 46 min. Cause: the session's Claude Code process ended mid-turn (no completion record of its last wait) and the machine
  rebooted on 2026-11-30 about 12:20Z; the session resumed on the app's CI event. No other session ran in between; `main` did not
  move; the demo kept `b48068776b84`. The keep-awake process ended with the reboot and was started again (PID 191659).
- **The PR's first CI run** on `b4806877` (run 46176030625): every check green but `Acceptance stage (prodlike)` (45 min 23 s) and its
  roll-up `Acceptance`: every recruitment, portal and journey class of the stage passed; **AC-WF-46j** failed in the s2s42 overlay
  («تعذّر الوصول إلى محرك الاعتماد» from idcard-web, about two minutes after the overlay recreated hr-core-web). That path (idcard-web →
  HR.Core's workflow, service to service) does not cross the careers route, and the staff routes forward what they did; the failed
  jobs were rerun (attempt 2, 2026-12-02 20:15Z).

## F5 — The report, the merge, the note

- `reports/fix-careers-ref-final-report.md` committed (`07853040`) with F4's commit (`43cac8b2`); both pushed 2026-12-02 20:24:49Z.
  The first run's partial rerun could not start: the acceptance images artifact of 2026-11-28 had expired; the push started a full
  run on the final head.
- **PR #62's checks on `07853040`:** all 16 green — Gitleaks, Reuse check, Dedupe, CodeQL (15 min 38 s), E2E (14 min 49 s), CI
  (46 min 2 s), Acceptance images (17 min 28 s), the stages lab-main (32 min 18 s), lab-rest (16 min 9 s), prodlike (50 min 7 s,
  AC-WF-46j green this time), prodlike-cycle (16 min 38 s), prodlike-final (51 min 27 s), prodlike-policy (11 min 5 s), leastpriv
  (16 min 45 s), meta, and the roll-up Acceptance. From the push to the last check: 70 min 29 s.
- **Merged** with `gh pr merge 62 --merge` at 2026-12-02T21:36:17Z: merge commit `fcfebe20`. `main` pulled (fast-forward). The
  post-merge `ci` run on `main` (46976119994): success in 74 s.
- This note on the local branch `docs/fix-careers-ref-merge-note` (no second PR; the next plan brings it in, as PLAN-60's).
- The keep-awake process (PID 191659) stopped; the CI clone `/home/omar/fixref-ci-clone` removed. No acceptance container or volume
  left; the demo runs `b48068776b84`.
- Finished F5 (UTC): 2026-12-02T21:40:00Z

## Server changes (with undo)

| When (UTC) | Change | Undo |
|------------|--------|------|
| 2026-11-28 18:31:49 | Backup `/opt/hrm/backups/pre-fix-careers-ref-20261128T183149Z`, verified | delete the folder when no longer needed |
| 2026-11-28 18:42:55–18:54:43 | Deploy `b48068776b84` (previous `8e022f910a36`) | `scripts/vps/deploy.ps1 -Rollback` (restores `8e022f910a36`; a cookie filter and a view, no data) |

## Durations

- Lab stack start (F0, no build): 905 s.
- F1: Debug build 484 s; Release build 484 s; unit suite 653 s; format check 310 s.
- F2: images 65 s + 170 s (+ a failed first try at Docker Hub) + 191 s (the review's view change); lab stack 934 s; AC-HCM-30/31/22
  about 8 min; the lab journey 12 s; the review ran 15 min beside the stack; prod-like stack 903 s (+50 s waiting for the load);
  the prod-like journey 35 s; AC-UX-67d 10 s.
- F3: Testcontainers 933 s; local CI steps 46 min; pre-push 73 s.
- F4: backup 52 s; GHCR build 9 min 57 s; deploy 11 min 48 s (record 598 s); the new server check 210 s; the chain of 11 checks
  27 min, the two reruns 4.6 min; smoke 57 s. CI attempt 1: prodlike stage 45 min 23 s.
- Stood still: about 4 days 0 h 46 min (2026-11-28 19:26Z → 2026-12-02 20:12Z), the session's process ended and the machine rebooted.
- F5: PR #62's final run 70 min 29 s (from the push to the last check); the post-merge run 74 s.
- **Whole task:** 2026-11-28 15:26:09Z → 2026-12-02 21:40Z, of which about 4 days 0 h 46 min stood still; working time about
  5 h 20 min (4 h 00 min on 2026-11-28, 1 h 28 min on 2026-12-02).

## Next step

None: the task is done. The owner's decision on a candidate notification provider (`Notifications:Candidate:Provider`, SMTP and SMS
credentials) stays open; see the final report.
