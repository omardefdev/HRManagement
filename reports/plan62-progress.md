Started (UTC): 2026-12-04T08:12:37Z

# PLAN-62 — progress (checkpoint)

Main folder: `/home/omar/HRManagement` (the owner's Linux notebook). Branch `feature/plan-62-sep-access-cutoff-clearance` from
`origin/main` = `e75e1ed5`.

## P0 — timing, keep-awake, preconditions, baseline

- Keep-awake: `systemd-inhibit --what=sleep:idle --who=plan62` PID 473041 (`artifacts/plan62/keepawake.pid`), started 08:13Z.
- **Preconditions (08:13–08:15Z):**
  1. No other session working: two idle Claude Code sessions of the desktop app (PIDs 189595, 381779, started ~1.5 days ago, cwd this
     folder, no child process) — the DEMO-PAY/PLAN-61 sessions, idle. CANDIDATE-NOTIFY not running; `fix/candidate-notifications` untouched
     (its head `6c97e062`, postponed note). Main folder, on `docs/plan-61-merge-note` at start.
  2. `git fetch origin`: `origin/main` = `e75e1ed5` holds `e75e1ed5` (PLAN-61, PR #64) and `e569ce0a` (DEMO-PAY, PR #63).
  3. Working tree clean (no `global.json` / `tmp-vendors.html` edits present).
  4. `ssh hrm-vps whoami` → `hrm`; ED25519 host key `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto` (known_hosts lines 14–15).
  5. `gh auth status`: `omardefdev` active, scopes `gist read:org repo workflow`.
  6. Today 2026-12-04 < 2027-01-31 (STR-002).
- P-1: branch created; PLAN-61's merge note cherry-picked (`d8360d16`, identical to `cff33c88`); the prompt (pasted into the session)
  written verbatim from the session's text to `docs/acceptance-plans/execution/PLAN-62-AGENT-PROMPT.md` and committed (`44d99ac4`);
  `docs/plan-61-merge-note` deleted after checking its content is on the branch. The branch's upstream unset (no push to main by mistake).
- Baseline build `dotnet build HRManagement.slnx -warnaserror`: 0 errors, 0 warnings, 8 min 06 s (08:14:45Z → 08:22:52Z).
- Baseline filter (P-3 0.2): unit 261/261; integration 48 passed, 22 skipped (Testcontainers off), 0 failed.
- Realm render (P-3 0.3, static): Production, Demo, Acceptance and the Local template — `directory-sync` present with
  `serviceAccountsEnabled`, **no service-account user entry, no `realm-management` role in any**; the profile declares `tenant_id`,
  `scope_org_unit_id`, `acceptance_fixture`, `employee_id`.
- Demo, read-only (08:26Z, one-off Keycloak container on `container:hrm-keycloak`, 640 MiB): `directory-sync` present; its service
  account holds `default-roles-hrmanagement` only, no `realm-management` role; **the live profile declares no custom attribute**
  (username, email, firstName, lastName only; `unmanagedAttributePolicy` unset); realm users 24, all enabled; `KEYCLOAK_DIRECTORY_SYNC_SECRET`
  present and non-empty in `/opt/hrm/shared/.env` (count 1, value never read into the session); client-credentials token for
  `directory-sync` → HTTP 200 with an access token; a users query with it → **403** (no admin role). Keycloak at 1019 MiB of 1 GiB.
- Demo data (read-only psql): 500 accounts, all with an employee, **none with a `KeycloakUserId`**; 425 active, 75 inactive (OnLeave 25,
  Seconded 25, Terminated 15, Retired 10); assignments with `ReturnedAt` and not `Returned`: 100 `Active`, 19 `Withdrawn`; open 220
  `Active`; IT separation tickets 0; devices 200 assigned, 100 not; active insurance cards of terminal employees 0; separation records
  Cancelled 3, Draft 10, Executing 16 (29; the prompt said 28 with Cancelled 2 — one more cancelled record than PLAN-61's report).
- **Reconciliation prediction on the demo:** 75 candidates (inactive with an employee, all `emp###`), none linked, no Keycloak user of
  their username → nothing disabled in Keycloak; no administrator, `hradmin` or `e2e-*` among them.

- Prod-like baseline stack (PLAN-61's local images = main's code; `acceptance-reset.ps1` then `acceptance-up.ps1 -Profile ProdLike
  -UseLocalBaseImages -NoBuild`): reset + up 08:28:53Z → 08:44:22Z (**15 min 29 s**), verification Pass; readings 08:44–08:46Z; `down -v`
  08:47Z (needs the acceptance env: `artifacts/plan62/stack-down.ps1`). Findings in `reports/plan62-baseline.md`.
- Known red, before: `pol049-validate.ps1` FAIL (28: the enforce client vs governed owners); `acceptance-baseline-validate.ps1` exit 1
  (summary totals vs evidence).
- Paths inventory (read-only subagent, 17 min): `artifacts/plan62/p0-paths-inventory.md`.
- Finished (UTC): 2026-12-04T08:50Z

## Decisions (with reasons)

(see the final report §3; recorded here as they are taken)

## Server changes and their undo

none yet

## Open issues

none yet

## Next step

P1 — the code is drafted (AuthUser fields, client calls, IdentityLeaverService, snapshot store, party, safety nets, reconciler + job,
admin API + policy, users screen list, Edit guard, unit tests Sep062IdentityLeaverServiceTests / Sep062AuthPartyTests); next: the
migration `SEP062_IdentityLifecycle` (dotnet ef), build, the P1 tests, guards, format, commit.
