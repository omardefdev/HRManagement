Started (UTC): 2026-12-06T22:39:47Z

# PLAN-65 progress — wave 1's live verification and the documents' truth (V1)

Main folder: `/home/omar/HRManagement` (the owner's Linux notebook). Branch `feature/plan-65-wave1-verification-docs` from
`origin/main` `87c19e26`. Keep-awake: `systemd-inhibit` PID 1468849 (`artifacts/plan65/keepawake.pid`).

## P0 — preconditions and baseline

Finished (UTC): 2026-12-06T23:12:03Z (inventories and baseline: 22:40Z → 2026-12-06T23:12:03Z)

- Preconditions (22:40Z): no other plan session running. Claude processes: this one; 3976657 (main folder, 1 day, idle, no
  children); 1141559 (worktree `.claude/worktrees/ecstatic-goodall-0ed39e` on `fix/wf46j-approval-path-ready`, idle, no
  children) — FIX-WF46J's session; its PR #68 is open and running CI on GitHub (not touched; if it merges first, merge main).
  CANDIDATE-NOTIFY not running (branch `fix/candidate-notifications` untouched). `origin/main` = `87c19e26` (PR #67 merged).
  Working tree clean. `ssh hrm-vps whoami` = hrm; the ED25519 host fingerprint is the one the prompt names (checked with ssh-keygen -F); demo runs
  16 containers on `0f59b5c63236`, 43 GB free. `gh` active account omardefdev with repo+workflow.
- Commits: `2eb5c0af` PLAN-64's merge note (cherry-picked from `docs/plan-64-merge-note`, then that branch deleted),
  `cdd53a41` this prompt file (written from the pasted session text).
- **PLAN-64's 17-hour merge delay — cause (its merge note):** after the last push (03:22Z) the final run hit the AC-WF-46j s2s42
  flake; "the session was idle until 19:32Z" — the turn had ended and nothing woke it until the owner wrote. The failed jobs were
  rerun at 19:33Z and merged at 20:15Z. Lesson kept here: never end the turn while a run is pending; rerun an environment flake
  at once, in the same turn.
- **The reuse on main (P-9):** a push to `main` after a merge runs `Dedupe post-merge run`, which skips every heavy job when the
  PR's green run tested the same tree (run 47696528720 on `87c19e26`: everything skipped, no acceptance artifact). A manual
  `workflow_dispatch` run never reuses (acceptance-reuse.ps1: "never for a push, a manual or scheduled run") and runs `meta`
  (D-QA-66-1) → P-9 uses `gh workflow run ci.yml --ref main`.
- **The two red validators:**
  - `acceptance-baseline-validate.ps1 -Committed`: FAIL (152) — every committed folder is stale (code tree `54932f664e5e` ≠
    HEAD's, older than 30 days). Main's latest artifact (run 47636563212, scheduled, on `8e99e0c9`): 100 ACs, 59 proven, 25
    passed-not-proving, 8 stale, 6 not run, 1 fail (AC-WF-46j flake), 1 blocked (AC-09); validated against today's ownership it
    misses AC-SEP-64 (added after that commit).
  - `pol049-validate.ps1`: FAIL (28) — not a document or matrix: its regexes parse `PolicyDomainCatalog.cs` in the old shape;
    PLAN-67 (`0a1abee5`) added `NameAr` to every descriptor (`OutOfScope(domain, nameAr, owner, reason)`; `NameAr = …` between
    `Domain` and `Status`), so the script finds 0 governed / 0 out-of-scope domains. Recorded with owner POL (the validator of
    PLAN-49 against PLAN-67's catalog shape); not a G-POL-16 document.
- `acceptance-verify.ps1` writes only into its own `create temp table` tables (acceptance_breakdown, acceptance_references):
  allowlisted. `acceptance-reset.ps1` writes no SQL (no entry needed).
- Inventories (two read-only subagents): `artifacts/plan65/baseline/docs-inventory.md` (cards: 190, Done 170 = 159 plain + 11
  bold, Blocked 6, other 1, no status 13; ReadyForSign-off in 86 files under docs/ (84 without PLAN-65's own), 37 UAT packs,
  every signature table empty) and `artifacts/plan65/baseline/ac-brief.md` (per-class design for AC-01..37).
- Key findings for P2 (from the brief): AC-29's expiry cannot run on either stack (Local file provider, no expiry; grant ≥1 h);
  AC-10 needs the pol49 overlay (the only Enforce binding, Core.Recruitment); AC-03's audit reason likely NULL at the gateway
  (product gap candidate); AC-05 possible X-Tenant-ID passthrough after exit (to check); AC-08's assign-tenants touches every
  PLATFORM-tenant row (run isolated); Int003:148 still `Consumed || Published` (two lines); HireSeparationJourneyE2ETests :95,
  :169 `Ok || Status is >= 200 and < 500`.

## P1 — guards (in progress, uncommitted)

- Decisions:
  - Rule (a) reads `WriteDbChecks`, `WriteScenarioDbChecks`, `WriteAfter`, `WriteAudit` and `RecruitmentSession.Checks` (it writes
    after.json and db-checks) in every file of the acceptance project (subfolders too); a bare variable argument is followed to
    its `new {…}`. The evidence's provenance markers `explicitDomainSnapshot/explicitAuditQuery/explicitDatabaseQuery = true|false`
    were renamed to strings (`domainSnapshot/auditQuery/databaseQuery = "explicit"|"none"`, nothing reads them) so the rule has no
    exception at all.
  - Rule (b) reads C# code only (`CSharpSourceText`: comments, strings, char literals and interpolation holes blanked), so the 31
    shell strings `grep … || true` of the server checks are not flagged.
  - Rule (c): an E2E-project class (the journeys, `project` set) cannot carry the acceptance project's attribute; an excluded
    class (drills, server checks) may carry it. `AcceptanceGateTests` now carries it: its two "unmarked" detection tests moved
    into an unmarked private stand-in class (`OptionalSample`), meaning kept.
  - Rule (d): Plan trait = the AC's owner plan in ac-ownership.json; for wave-2 owners (QA-G, COD-G) the plan that wrote the
    class (AC-14 → 04, AC-17/18 → 05, AC-22 → 06, AC-34/35/36 → 13); infra classes by their header (00, 33, 41); the server-check
    partials of `AcOps36VpsBootTests` per file (36..64, FIX-CAREERS-REF); DemoPayrollPreparation → DEMO-PAY; Wave 1 for 34..65.
  - The old PLAN-33 rules keep their top-folder scope (DemoTools' raw `Skip.If` is the tool's opt-in gate).
  - SQL guard: `scripts/**/acceptance-*.ps1`; the allowlist matches file + statement + exact line content; stale entries fail.
    AC-08's script now seeds a new orphan per run (no UPDATE reset, no DELETE).

## Next step (exact)

P1: fix the 63 constant-evidence calls the guard lists (outside P2's rewrites: read the asserted values instead), the Int003
tautology, then the unit filter + architecture project, format, commit P0 (baseline) and P1.
