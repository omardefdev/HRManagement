# PLAN-76 — final report: the legal ladder of sanctions and its effects across the services (ER-B)

The plan file `docs/acceptance-plans/PLAN-76-er-sanctions-ladder-effects.md` was not in the repository (not on `origin/main`, not in the
tree, no wave-2A package): the prompt (`docs/acceptance-plans/execution/PLAN-76-AGENT-PROMPT.md`) was the specification. Built in the
build-phase form (owner, 2026-12-17); GitHub's CI on the PR is the gate. What happened after the push (the PR's run, the demo, the merge)
is in the session's reply and `artifacts/plan76/after-push.md`, not here.

## For the owner

**What changes for the people who use it.** A disciplinary decision no longer chooses one of four words: it names a **sanction of the
agency's published catalogue for the employee's service regime** (HR.Core says which regime his open employment record names). Each
sanction carries its legal source and article and its effect — a deduction of a percent of the base for a number of months, a suspension
of a number of days with a percent of pay kept, months of promotion and raise blocks, months until erasure. The effect is frozen when the
decision is submitted, and every approver sees the sanction's name, reference and effect. The chain follows the sanction's category
(minor, major, dismissal). When the effect leaves (at finality, or at the approval of an expedited execution), it happens **once in every
service**: Payroll schedules monthly installments under the catalogue's monthly cap and a suspension's unpaid days; HR.Core suspends the
employee from that day and returns him by itself the day after the last day (nobody can lift it by hand), takes those days out of his
attendance, and refuses his promotion by name while a block is in force; the archive keeps one record of the decision; a dismissal opens
its separation draft as before. An appeal that revokes or lightens a decision already executed returns what a run already deducted by
one positive line in the first regular run, cancels what was not deducted, lifts a suspension, and ends the blocks — once.

**What only you can do before a real agency issues a penalty with an effect:** every `certifiedTextHash` of the legislation register is
still a placeholder, so a real catalogue can publish **types without an effect only** (a warning) until you **certify the legal text**
(its hash in `docs/syr/legislation-register.json`) **or sign a dated STR-002 exception about discipline** in
`docs/str-legal/control-catalog.json` — one linked to a control of the `discipline` domain — and the type cites it. The catalog has no such
control yet: its active exceptions (Law 50's `EX-STR2-LAW50-UNCERTIFIED` among them, which is about the civil-service regime) ground no
sanction. Agents added no exception, no control and changed no hash. The catalogue is edited by compliance, reviewed by a second compliance user,
certified by a holder of `er-decision-authority`, and published by the reviewer or the certifier — three different people.

**The lab catalogue is not the law.** It exists only where the seed profile is `Demo` or `Acceptance` (the demo server and the acceptance
stacks), one version per regime, every page saying «مختبري — ليست قيماً قانونية»; its values (cap 25 %, `LAB-WARN`, `LAB-DED-10x3`,
`LAB-DED-20x2`, `LAB-PROMO-12`, `LAB-SUSP-10`, `LAB-DISMISS`, all citing Law 50/2004 art. 137) are placeholders for testing. A database
carried to a real installation issues nothing from it.

**The rules as built, for you to confirm:**
1. An installment is **priced once**, from the base of the active pay profile on the effect's day, rounded by the configuration.
2. The **cap** covers the employee's disciplinary installments of all his decisions in one month, and is kept **when they are
   scheduled** (an installment is cut to the room left; with no room it is not written; nothing moves to a later month).
3. A **suspension counts calendar days from the effect's day**, ends by itself the day after its last day, ends the employee's access
   while it lasts (Auth.Directory already acts on `Suspended`; unchanged), and takes its days out of his attendance summary. Its unpaid days
   are priced as an absent day: on the 30-day basis the base ÷ the divisor per calendar day; otherwise the base ÷ the month's working days
   per working day.
4. A **block and an erasure count from the effect's day**; erasure is by the period alone and deletes nothing.
5. **The effect is frozen at submission** (a rejected decision submitted again freezes again).
6. **The disciplinary authority certifies the catalogue** (until ER-D's legal officer).
7. **A return is a positive line in the first regular run**; a posted run, a payslip or an applied row is never changed.
8. **An executed separation is never reversed by the system**: a revoked dismissal cancels its draft; one that moved on is flagged for a
   person (an open intervention).
9. A row is due **in its own month, or the first later month whose regular run is not calculated yet**.
10. **An appeal never asks more of any kind than the original:** besides Compliance's lower rank, the standing effect's installments and
    unpaid days are each trimmed to what the original's asked, and it adds no suspension or block and lengthens none.
11. **Overlapping suspensions cost one day's wage a day:** the suspension scheduled first prices the shared days.
12. **The days of a suspension** run from the effect's day to the day before it ended (its return, or an appeal's lift), so a suspension an
    appeal shortened after its new last day still counts, in attendance, the days the employee was away.

**For you to look at:** the decisions in flight without a type, the appeals pending on older decisions, the employees suspended by hand
and the active employees whose open record names no regime on the demo are listed in the session's reply (nothing was changed).

## What was built

- **P1 (catalogue).** `DisciplinaryCatalogVersion` / `DisciplinarySanctionType` (`ER076_SanctionCatalog`, forced RLS; one published version
  per agency and regime), `SanctionCatalogRules` (a type's rules, the three people, the lower rank), `DisciplinaryCatalogService`,
  `DisciplinaryCatalogController` and its two pages, three policies (`Compliance.CatalogAccess/CatalogCertify/CatalogPublish`) with the
  authority's named paths (details, certify, publish). The gate `DisciplinaryLegalSourceValidator` reads the shipped legislation register
  and the STR-002 catalog by date. `LabSanctionCatalogSeeder` (Demo and Acceptance only, at every start). `ServiceRegimeListRules` reads
  the regimes pack.
- **P2 (typed decision).** The form takes the type's id; `DisciplinarySanctionResolver` (HR.Core's regime through `active-regimes`, given
  its own policy `HrCoreActiveRegimeS2S`; the refusals by name); the snapshot (`ER076_DecisionSanction`); the chain by category; «modified»
  by rank; `DisciplinaryEffectDto` and four new members of the two messages; `EffectFrom` and `ErasureDueOn`.
- **P3 (Payroll).** `DisciplinaryDeductionSchedule` (`ER076_DeductionSchedule`, unique on the decision), `DisciplinaryDeductionPlanner`
  (pure), `DisciplinaryEffectScheduler`, `DisciplinaryAppealDecidedConsumer`; the dead pricing of `PenaltyDays` by 22 removed; the payslip
  line named in Arabic.
- **P4 (HR.Core, Movements, Archive, Contracts).** `ActiveSanction` (`ER076_ActiveSanction`) and `Employees.DisciplinarySuspendedUntil`,
  `DisciplinarySanctionService`, `DisciplinarySanctionConsumer`, `SuspensionReturnJob`, the source `DisciplinarySanction` and the refusal of
  a manual lift, the suspended days out of both attendance summaries, `active-sanctions` for HR.Movements, «العقوبات النافذة» on the
  employee's page; `ActiveSanctionCheck`; the archive item's source key (`ER076_ArchiveItemSource`) and `DisciplinaryArchiveConsumer`;
  `DisciplinaryDismissalAppealConsumer`.
- **P5.** AC-ER-76a..g (`AcEr76SanctionsTests`, prodLike isolated after the main group, required), the fixture `AC-ER-76-sanction-aged` and its script,
  `AcEr76VpsChecks.cs`; unit tests `Er076CatalogGovernanceTests`, `Er076DecisionSanctionTests`, `Er076InstallmentTests`,
  `Er076RevisionTests`, `Er076SanctionEffectsTests`; `Er076SanctionEffectsPostgresTests` (8, on PostgreSQL as each `*_app` role).
- **An independent review** (a subagent given the code) before the stack, fixed in one commit with tests: the gate's exception must be
  about discipline (D-13); an appeal never asks more of any kind (D-14); overlapping suspensions priced once, and a per-employee lock so two
  decisions at once never pass the cap together (D-15); a suspension's days to the day before it ended; an appeal on a dismissal that joined
  another cause's open record flags it, and one with no record is logged rather than retried; the archive treats only its own index as a
  duplicate. Running the wider unit set also caught P3's scheduler setting an input's approval state and origin, which PLAN-54's guard
  reserves to the manual-input commands (it now keeps the entities' defaults).
- **The local prod-like stack** (AcEr76, AcEr75, AcSep61, AcWf46, AcV1T68; main and isolated): the first run found one product defect —
  the decision form read the chosen type with a cycle EF refuses in a no-tracking query, so every valid Create/Edit post answered 500
  (fixed, with a unit test that reproduced it). The rerun of the four failed classes passed every scenario but AC-ER-76b, whose «calculated
  again» step was wrong (a calculated run's results are frozen and never calculated again): it now proves «once» as the product does (the
  rows carry the run, a second calculation is refused, the cancellation frees them), and AC-ER-76 alone passed 7/7. One start was lost to
  an outside prune of created containers on this machine.

## Where this prompt departed from the plan, and the outcomes

- **No plan file:** the prompt was the specification.
- **No new message types:** the two existing messages gained the effect by addition (REL-004); consumers know a typed message by `Effect`.
- **Frozen at submission:** yes, and refrozen on a resubmission.
- **No environment switch:** the lab catalogue is seeded by the two profiles; the gate's refusals are proved on the ordinary stack (AC-ER-76a).
- **Certifier = `er-decision-authority`:** no new realm role.
- **No new calculation rule in Payroll:** installments and unpaid days are `DeductionRecord`s the calculation already reads.
- **The receipt line stays** (`DisciplinaryAction-{id}`).
- **No erasure job:** the erasure's day is stored and read.
- **The archive record at publication of the effect:** yes.
- **Two rules against a double effect:** suspended days are not working days in attendance; no manual lift.
- **The lift by an appeal proved on PostgreSQL** (one persona holds `er-decision-authority`).
- **Time by indexed fixtures:** `AC-ER-76-sanction-aged` and PLAN-75's `AC-ER-75-notification-aged`.
- **No evidence committed.**
- **Further departures, each recorded in the progress file:** (D-1) HR.Core's employee form now opens the «unclassified regime»
  exception for the initial record it makes (as a hire does), so a form-made employee is classified on the regimes screen — the product's
  way the older classes' subjects get their regime; (D-6) Publish is one of the certifier's named posts (the publisher may be the
  certifier); `HrCoreInternalS2S` now admits Payroll alone (its only route left is `payroll-blockers`); `DocumentClassifications` are
  unique per agency and code (they were unique across agencies, which would refuse a second agency's `investigation-case`); AC-ER-76g's
  subject is hired by the hire path (a separation needs a contract).

## Older tests adapted (meaning kept)

`DisciplineJourney` (every decision names the lab type of its old word; every hire classified in law50 on the regimes screen), and with it
AC-ER-75, AC-WF-46's disciplinary scenarios and AC-SEP-61e; `AcWf46VpsChecks.cs` posts no type; PLAN-46/75 unit tests give their decisions
a lab type and a resolver (the inbox title now names the sanction); PLAN-61's handler test (penalty days price nothing now, the profile is
still untouched) and Payroll's consumer idempotency test (a typed effect, one schedule after two deliveries); PLAN-74's fakes gain the
sanctions fact and its flow host the fourth check; AC-V1T-68d's list of fixtures.

## Defects seen for later plans

- A review posted from a page opened before an editor's change still passes (the catalogue's review names no state of its types): the
  deferred list's item 10.

- The leave consumer set `OnLeave` whatever the status was (now it leaves a disciplinary suspension alone; a hand-made suspension still
  meets it).
- `DocumentClassifications.Code` was unique across agencies (fixed here; other seeded codes are scoped by the seed's prefix).
- Records.Archive's other consumers still deduplicate by title (PLAN-81 gives every item the source key).

## For the plans after

- **PAY-E:** the raise's block (stored, applied nowhere) and the other constant 22 of the unpaid-leave handler.
- **ER-C / ER-D:** the right of defence and limitation periods; the legal officer's role replaces the authority as certifier.
- **PLAN-82:** who holds `er-decision-authority` (certifies, decides appeals) and the reviewers of the catalogue in each agency.
- **PLAN-83:** the deferred list's PLAN-76 section (`reports/wave2a-deferred.md`).
- **The owner:** the certified text or a signed exception before any real type with an effect.
