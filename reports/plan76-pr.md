PLAN-76 (ER-B): the legal ladder of sanctions and its effects across the services.

- **A governed catalogue of sanctions** per agency and service regime (Compliance): each type with its legal source, article and effect;
  edited, reviewed and certified by three different people before it is published; a type with an effect only on a certified source or a
  cited, active STR-002 exception linked to a control of discipline (none exists yet, so no real type with an effect can be published today). A lab catalogue, marked «مختبري — ليست قيماً قانونية», is seeded by the Demo and Acceptance profiles only.
- **A decision names a type of the published catalogue** of the employee's regime and freezes its effect at submission; the chain follows
  the category; the two existing messages carry the effect by addition (REL-004).
- **The effect once in every service:** installments under the cap and a suspension's unpaid days (Payroll); the sanction in force, a
  suspension that starts and ends by itself and cannot be lifted by hand, its days out of attendance (HR.Core); a promotion refused by name
  while a block is in force (HR.Movements); one archive record per decision with no free text (Records.Archive); the dismissal's draft
  (HR.Contracts).
- **Compensation:** an appeal that revokes or lightens an executed decision returns what a run applied by one positive line, cancels the
  rest, lifts the suspension — once; it never asks more of any kind than the original. Overlapping suspensions are priced once, and one
  employee's disciplinary rows are written one decision at a time (the cap).
- **Migrations:** `ER076_SanctionCatalog`, `ER076_DecisionSanction` (compliance_db), `ER076_DeductionSchedule` (payroll_db),
  `ER076_ActiveSanction` (hr_core_db), `ER076_ArchiveItemSource` (archive_db); new tenant tables ENABLE + FORCE row security.
- **Acceptance:** AC-ER-76a..g (`AcEr76SanctionsTests`, prodLike isolated after the main group, required); fixture `AC-ER-76-sanction-aged`; `AcEr76VpsChecks.cs`.
- Report: `reports/plan76-final-report.md`. Deferred to the wave's end: `reports/wave2a-deferred.md` (PLAN-76 section).

🤖 Generated with [Claude Code](https://claude.com/claude-code)
