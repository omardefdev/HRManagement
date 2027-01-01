## PLAN-85 — guarded input: what can be chosen is never typed (UX-C)

- **No typed id, no typed code.** Thirty-two fields that asked for an identifier and twenty-one that asked for a code are now pickers, uploads or lists, or are no longer asked for.
  One declaration on the field (`[HrLookup]`, `[HrReference]`) draws the picker, says what it follows and is checked on the server.
- **What the list offers is what the server accepts.** One filter (`PickedValueFilter`) in every service with a picked field refuses a forged value, an ended code, a person who left,
  and another's contract or unit, by the field's name in Arabic, and nothing is saved. When HR.Core does not answer, it refuses too.
- **Fields that follow another** (a unit, a contract, a position, a card, a grade) wait for it, offer only what fits, and are emptied when it changes. A transfer starts from the employee's own unit.
- **Old values** stay while they were once right, and are marked «قيمة قديمة» and asked for again when they name nothing.
- **Every refusal is shown and in Arabic;** years, dates and amounts have their limits at the field; lists are whole, or say that they are cut. Two dead forms of the workforce plan work.
- **The reference's page** manages grades, job classifications, qualifications and currencies, in the default agency too; the first own code brings the national rows with it.
- **A guard without a ceiling list** (`InputFieldGuardTests`): 732 forms, 2,250 fields, sixteen exceptions, each with its reason.
- **AC-UX-85a..f** on a table of every converted form. No migration, no new role, no new setting; one scope for `svc-it-infra` (`hr-core.lookup`).
- **Carries a repair of seven older acceptance classes** that broke with the calendar on 2027-01-01: they asked for the vacant positions of «this year», and the seed's are of 2026.

Report: `reports/plan85-final-report.md`. How a new field is added: `docs/UX_002_VERIFICATION.md`. Rollback: `docs/OPS_VPS_SINGLE_HOST.md` (PLAN-85 section).

🤖 Generated with [Claude Code](https://claude.com/claude-code)
