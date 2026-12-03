## DEMO-PAY: the demo server ready to show a full payroll cycle

A side task outside the plan sequence (prompt: `docs/acceptance-plans/execution/DEMO-PAY-AGENT-PROMPT.md`). **No runtime code
changes, nothing is deployed:** the demo keeps its tag `b48068776b84`.

### What this branch adds

- **Four demo users** in `docker/keycloak/realm-manifest.json` (`demoUsers`, 20 → 24), one payroll role each:
  `e2e-payroll-approver-2` (`payroll-approver`), `e2e-payroll-poster` (`payroll-poster`), `e2e-auditor` and `e2e-auditor-2`
  (`auditor`). They reach the live realm through `scripts/vps/add-demo-user.sh`, as before.
- **`DemoPayrollPreparation`** (`src/Tests/HRManagement.AcceptanceTests/DemoTools/`): an opt-in tool, not a check. It runs only with
  `DEMO_PAY_PREP=run`, `DEMO_PAY_STEP` naming the step and `VPS_SSH_HOST=hrm-vps`, one step per command, is listed in `tests/acceptance/ci-scope.json` `excluded[]`, and its name holds no
  «Vps», so neither CI nor a sweep of the server checks runs it. Every act goes through the product's screens and APIs as the person
  who owns it; psql only reads. Steps: the users, the regimes, the accounts, M1's and M2's attendance, the rehearsal of M1, X held
  again for the live demo, `PrepareNextMonth`, and a read-only status.
- **Five helpers of `AcOps36VpsBootTests`** (`AppDomain`, `DemoPassword`, `NewClient`, `SignInAsync`, `Sql`) go from `private` to
  `internal`, nothing else changed in them.
- **The older server checks whose premise was «no money moves on the demo»,** adapted with their meaning kept:
  - AC-PAY-55 migration: no account without a registrar; every account is the checks' (`CHK55`) or the preparation's (`DPAY`); no
    line or snapshot pins any other;
  - AC-PAY-55 account, second account, screens: a check's account is a second one beside the account in force; the account check,
    whose verification retires the account in force, gives the employee back the preparation's account; each ends with nothing of
    the checks open and the preparation's accounts in force as they were;
  - AC-PAY-55 readiness: reads a run calculated before any account existed;
  - AC-PAY-56 migration: «every demo run is at revision 1, never posted or cancelled» is asserted on the seeded runs (no creator);
    the runs a person made in the demo's months must be regular runs of the demo's processor, none cancelled with the checks' reason;
  - AC-LVA-57 migration: a record the migration saw is manual or leave-made; bulk-entry records a person wrote after the migration's
    deploy are counted on their own;
  - AC-LVA-57 gate: reads a demo run whose month nobody closed («everyone is missing»).
- **The presenter's script in Arabic,** `docs/runbooks/demo-payroll-cycle.md`; the OPS section in `docs/OPS_VPS_SINGLE_HOST.md`.

### The demo server (done beside this PR's checks, recorded in `reports/demo-pay-progress.md`)

M1 = 2026-10 rehearsed to `Settled`; M2 = 2026-11 closed, with no run. Backup first:
`/opt/hrm/backups/pre-demo-pay-20261202T220053Z` (verified). The undo is that backup's restore.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
