Started (UTC): 2026-12-03T11:55:41Z

# PLAN-61 — progress (checkpoint)

Main folder: `/home/omar/HRManagement` (the owner's Linux notebook). Branch `feature/plan-61-sep-legal-types-single-entry` from
`origin/main` `e569ce0a` (DEMO-PAY merged through PR #63 after FIX-CAREERS-REF's `fcfebe20`; the prompt says `fcfebe20`).
Keep-awake: `systemd-inhibit` PID in `artifacts/plan61/keepawake.pid` (1509766).

## P0 — preconditions, branch, baseline

Preconditions (2026-12-03T11:56Z):
1. No other session running (`list_sessions`: CANDIDATE-NOTIFY not running, postponed by the owner at its N0 step 2, unmerged, its branch
   `fix/candidate-notifications` local only; DEMO-PAY merged, PR #63). Session started on `docs/demo-pay-merge-note` (a merge-note branch).
2. `origin/main` = `e569ce0a` holds `753c1ef3` (PLAN-60, PR #61), `fcfebe20` (FIX-CAREERS-REF, PR #62) and `e569ce0a` (DEMO-PAY, PR #63).
3. Working tree clean (only this progress file untracked). No `global.json`/`tmp-vendors.html` edits.
4. `ssh -o BatchMode=yes hrm-vps whoami` = `hrm`; host key ED25519 `SHA256:qWIfQls882KM/nQ99yV/WFU2Wk08t6DIb8o+pUMGsto` (unchanged).
   The demo runs `b48068776b84` (16 containers with that tag), 28 G free on its `/`.
5. `gh`: `omardefdev` active, scopes `repo`, `workflow`.
6. Today 2026-12-03 < 2027-01-31 (STR-002).

Decisions recorded at P0:
- **DEMO-PAY merged before this plan** (prompt: "if one merged, keep what it set up"): its merge note `docs/demo-pay-merge-note`
  (`05f75dc8`) is cherry-picked too, beside PLAN-60's (`4c96ae42`) and FIX-CAREERS-REF's (`b524f28f`); the three branches deleted after
  checking their content is on this branch. What it set up and this plan keeps: realm users `e2e-payroll-approver-2`,
  `e2e-payroll-poster`, `e2e-auditor`, `e2e-auditor-2`; 500 of 500 demo employment records classified `law50`; M1 = 2026-10 posted and
  settled, M2 = 2026-11 closed with no run; 424 `DPAY` accounts in force. Its server checks (`AcPay55`, `AcPay56`, `AcLva57` adapted)
  join the older ones in P8. The P-16 deactivation list on the demo uses `e2e-payroll-approver` (a demo payroll approver).
- The prompt was pasted into the session: written to `docs/acceptance-plans/execution/PLAN-61-AGENT-PROMPT.md` from the session's text and
  committed (`dd1e0c95`).

P0 results (details in `reports/plan61-baseline.md`):
- Build 0/0 (4 min 27 s); filters unit 337, integration 72 (+14 skipped), Testcontainers 86 — all green. `pol049-validate` FAIL (28) and
  `acceptance-baseline-validate` exit 1 on `main` (recorded).
- Inventories (two read-only subagents, ~5 min and ~12 min, in parallel with the build): condensed into the baseline (they could not
  write files: read-only mode).
- 0.3 Pass on a baseline stack from the existing images (ready in 906 s, first attempt; down in 6 s).
- 0.4: no empty-employee record and no dismissal marker on the stack or the demo; the demo's one open `EndOfContract` Draft (law50) will
  be refused by the catalog (listed for the owner).
- Personas: `a-leaver-53` = HQ 62, `a-disciplined` = HQ 36. Month window `2032-01..2032-06`.
- Demo picture `artifacts/plan61/vps/picture-p0.txt` (12:12Z). Server changes: none.
- Finished P0 (UTC): 2026-12-03T12:31:00Z

## P1 — the catalog, the record's fields, the migrations

- Next step: P1 — the pack v2 (`docs/syr/service-regimes.json`), the reader (`ServiceRegimeSeparationRules`, v1 fallback,
  `GetTypeRule`, death), `SeparationType.Death`, `SeparationTypeCatalog`, the record's fields and the two SEP061 migrations, the
  factory/edit/submission/execution checks, the routing, `AllowedTypes`, the screens, then the tests P-12 adapts.
