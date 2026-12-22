## PLAN-75 — a governed disciplinary decision (ER-A)

G-ER-01 and the decision's parts of G-ER-06, G-ER-07 and G-ER-08 (`docs/HCM_006_EMPLOYEE_RELATIONS_GAP_STUDY.md`). Prompt:
`docs/acceptance-plans/execution/PLAN-75-AGENT-PROMPT.md` (build-phase form). Report: `reports/plan75-final-report.md`.

- **No decision without an inquiry:** `DisciplinaryInquiry` (forced RLS), assigned to an investigator (an employee, never the subject),
  closed by him alone (`er-investigator`, his `employee_id`) with the record of the hearing or the waiver (a file File.Storage registers)
  and a conclusion; one decision per inquiry; the investigator is excluded from the approval like the creator and the submitter.
- **The authority follows the penalty:** `DISCIPLINARY-APPROVAL` (warning), `DISCIPLINARY-APPROVAL-MAJOR` (suspension, «other») and
  `DISCIPLINARY-APPROVAL-DISMISSAL` (with hr-admin's legal review), the last two ending at `er-decision-authority`, distinct approvers;
  the guardrail table keeps each code's roles.
- **Notification, window, finality, then the effect:** the approval publishes nothing; the notification (acknowledged, or refused with
  two witnesses, with its document) stores a 15-day deadline; `DisciplinaryFinalityJob` makes it final the day after and only then
  publishes `IDisciplinaryActionTaken`, once; an expedited execution with its reason publishes at the approval.
- **A real appeal:** recorded inside the window, decided by an authority who took no part — upheld, modified to a lighter type, or
  revoked; `IDisciplinaryAppealDecided` (for PLAN-76).
- **Input models:** `DisciplinaryActionInput`, `ComplaintInput`; Compliance's entity-binding list 11 → 8.
- **Tests:** AC-ER-75a..f (prodLike main, required) with the indexed fixture `AC-ER-75-notification-aged`; `Er075*` unit tests;
  `Er075FinalityPostgresTests`; AC-WF-46d..g and AC-SEP-61e adapted; four read-only server checks (`AcEr75VpsChecks.cs`).
- **CI:** the prodlike stage's limits raised (stage 85 → 100, job 110 → 125) for the new class (QA-066).

Decisions approved before this plan stay as they are (no state, never republished). The two roles must be given to people in every
agency (PLAN-82).

🤖 Generated with [Claude Code](https://claude.com/claude-code)
