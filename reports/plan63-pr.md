# PLAN-63: a true cancel and compensation, HR.Core's effects, and rehire (SEP-D)

Plan: `docs/acceptance-plans/PLAN-63-sep-saga-compensation-core-effects.md` · prompt: `docs/acceptance-plans/execution/PLAN-63-AGENT-PROMPT.md` ·
checkpoint: `reports/plan63-progress.md` · report: `reports/plan63-final-report.md`.

## What changes

- **A true cancel after the execution** (G-SEP-07): one cancel path, `CancelSeparationCommand` (`HrContracts.Approve`, a reason of 20+
  characters) → `Compensating` → `Cancelled` with its transaction. Every party gives back only what its separation took, by its marker
  (HR.Contracts, Payroll, HR.Core, IDCard, IT.Infra, Admin.Logistics, Auth.Directory, HR.Health); nothing older moves, no money moves.
  The saga keeps its mode: a resume compensates, never executes; late acknowledgements are recorded, stale executions answered with their
  compensation; the compensation has its own timeout; no `ISeparationCompleted` after a cancel; sagas before this release are left to a person.
- **HR.Core a real party** (G-SEP-05, G-SEP-13): the status checked before the acknowledgement, the position vacated with a `Vacated`
  version carrying the decision's number, a refusal after the completion an intervention; the repair of older positions
  (`api/establishment/admin/vacate-separated`, `scripts/sep063-vacate-orphan-positions.ps1`).
- **HR.Contracts a party** (the first of nine): the leaver's pending leaves and advances, and his approved later leaves, closed by marker.
- **Rehire by rule** (G-SEP-14): the eligibility a completed separation records; `Rehire` the one way out of a terminal status; the hire's
  link with its review; a new episode; the login enabled with the default role only.
- Six migrations (HR.Core, HR.Contracts ×2, IDCard, IT.Infra, Payroll), one with a data step under forced row security.

## Proof

- **AC-SEP-63a..h** (required, prodLike group `compensation` in the `prodlike-identity` job): 8/8 twice on one local prod-like stack;
  the other groups after it green (journey, AC-SEP-62, main, isolated, s2s42 but the known local-only/flaky two, leastpriv, lab).
- Unit, architecture, integration and Testcontainers suites; `sep063-validate.ps1` (+ `-SelfTest`) and the PLAN-60..62 validators.
- An independent review's findings fixed before the push. The evidence of record is this PR's run artifact.

🤖 Generated with [Claude Code](https://claude.com/claude-code)
