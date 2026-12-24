## PLAN-78 — the medical decision and its effect on employment (TBH-A)

Closes G-TBH-01 and what PLAN-61 left of G-TBH-02 (`docs/HCM_TALENT_BENEFITS_HEALTH_GAP_STUDY.md`). Prompt:
`docs/acceptance-plans/execution/PLAN-78-AGENT-PROMPT.md` (the plan file was absent). Report: `reports/plan78-final-report.md`.

- **Consent is a dated record** with its signed document (registered with the file store first: `svc-hr-health` gains
  `file-storage.references` and that one call), recorded and withdrawn from the record's page, written once; the record's edit takes an
  input model and touches no consent. Old consents carried over once (`TBH078_Consents`), none invented; the old columns stay.
- **The emergency override** for an urgent «لياقة للعمل» recommendation only, with a reason, reviewed by another clinician within 72 hours;
  the overdue listed and marked.
- **The committee**: the new role `hr-health-director` forms it, clinicians ask to join and are confirmed with a chair; a report needs the
  quorum (more than half of the sitting members, never fewer than three, the chair present, a majority of those present) and the
  director's approval (neither maker nor attendee); `IMedicalDecisionIssued` is staged once in the approval's save with `Notes` empty.
- **The effect is a request in the owning service**: HR.Core writes a history row only; HR.Movements opens an assignment request (limited
  duties, desk work) that the movements office decides; Payroll opens a compensation request with the explicit amount that Payroll's
  approver approves (one adjustment). Payroll's consumer of a single recommendation is gone.
- **A revision decision** (`IMedicalDecisionRevised`) cancels the original's Draft and open requests and marks what was carried out.
- **Proofs**: AC-TBH-78a..f (prodLike main), AC-SEP-61f through the committee, unit and PostgreSQL tests `Tbh078*`, four read-only server
  checks. Limits of the prodlike job + 20 (QA-066); prodlike-final's follow them (it waits for prodlike). AC-PAY-55c's precondition
  leaves out rejected adjustments, which no run takes (AC-TBH-78e leaves one).

🤖 Generated with [Claude Code](https://claude.com/claude-code)
