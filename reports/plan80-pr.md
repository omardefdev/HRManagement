## PLAN-80 — the governed training path (TBH-C)

Closes G-TBH-04, G-TBH-05 and G-TBH-07 (`docs/HCM_TALENT_BENEFITS_HEALTH_GAP_STUDY.md`). The prompt is
`docs/acceptance-plans/execution/PLAN-80-AGENT-PROMPT.md`; the report is `reports/plan80-final-report.md`.

- **An approved nominee completes:** `TrainingEnrollmentService` is the only code that adds a classroom enrollment — with its basis (an
  approved nomination, or the approver's direct enrollment with a reason), its checklist and its first step's evidence, in one save. One
  open enrollment per agency, employee and course (a partial unique index); the migration cancels duplicates and completes the checklists.
- **The approver is another person in another role:** `hr-training-approver` (realm role, persona `acc-a-training-approver`, demo user
  `e2e-training-approver`); `HrTraining.Approve` = hr-admin + the approver. Every actor comes from the session; every form takes an input
  model (the binding list is empty). No one decides a nomination, a plan or a mission he made.
- **A mission in two steps by an administrative decision:** Review → Approve (decision number and day) or Reject (final). `IMissionApproved`
  grows by `DecisionNumber`, `DecisionDate` (version 1) and is published once under a deterministic id. Payroll's consumer has its inbox;
  while `Training:Missions:AllowancesEnabled` is off (the default, set nowhere) Payroll writes nothing; on, one row per mission with a decision.
- **A certificate for a pass only:** a pass mark per course (60 by default), `Failed` with no certificate and no message; one register
  for the classroom and e-learning paths under a random 16-symbol code with a global index of codes; the holder's masked name from HR.Core;
  revocation with a reason; the certificates of before moved in under new codes.
- **The public verification:** `GET /verify/training/{code}`, anonymous, through the gateway's second anonymous route
  (`training-certificate-verify`, exact, GET, its own per-address limit, nothing of the visitor upstream, the code redacted); it shows the
  masked name, the course, the day and the status, and one 404 answer to anything else.
- **Nothing is erased:** Archive/Restore replace the four Deletes; no record of training is ever deleted; no relation cascades.

**Acceptance:** AC-TBH-80a..e, group `training` in the `prodlike-identity` job (limits 66/91). Locally on one prod-like stack: 5/5.

**Rollback:** `docs/OPS_VPS_SINGLE_HOST.md`, «التراجع عن إصدار PLAN-80».

🤖 Generated with [Claude Code](https://claude.com/claude-code)
