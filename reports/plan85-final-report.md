# PLAN-85 — final report (UX-C: guarded input)

The plan file `docs/acceptance-plans/PLAN-85-…` and the gap studies were **not in the tree**: the agent prompt
(`docs/acceptance-plans/execution/PLAN-85-AGENT-PROMPT.md`) was the specification.

## For the owner

**What you do now:** nothing to run.

**The rules as built, for your word:**

- **A person in a form is always an employee** (as PLAN-50 decided for delegations): the assignee of a ticket, the holder of a device or a permission, the investigator of a complaint,
  the receiver of goods. An old row that holds a login is still shown by its name.
- **A dashboard's owner is who made it,** and **a finding no longer asks for an audit:** nothing in the system records audits. An old number stays on its page.
- **A save asks HR.Core** (as D-84-3). While HR.Core does not answer, a form with a picked person, unit or code is not saved, and says so.
- **An old value** (D-85-3) that was once right (an ended code, a person who left) stays while nobody changes it. One that names nothing is marked «قيمة قديمة» and
  is asked for again at the next save.
- **Names and numbers that stay text:** who files a complaint and against whom, and who carried out a maintenance, may be from outside the agency; an optional picker of
  employees beside each fills the name in (D-85-1). A decision's number is typed until there is one register of decisions (D-85-2).
- **A deduction's type** is one of the agency's own or «خصم آخر». The words the system writes for its own deductions are refused.
- **A transfer and a loan start from the employee's own unit,** and the conditions of a change of regime are the server's.
- **On the edit of a commencement or a probation with no contract, the employee's only contract is chosen at once,** as on the creation.
- **The national number has eleven digits on the form too,** as in the Excel file, and a taken one is refused at its field.

**Who can add what.** The reference's page (`/ui/hr-core/ReferenceCatalog`, the office that already had it) manages four kinds: grades, job
classifications, qualifications and currencies. The pilot's own codes can now be corrected and stopped there. The national rows cannot be changed, and a code in use can only be given a last
day. A deduction's type is added on Payroll's own page.

**Who needs the role `file-storage`** (SEC-003): the officer who attaches the proof of representation to a disciplinary action, and the one who attaches the receipt of a
card. Both typed a file's id before; now they upload the file. Without the role the page says «لا تملك صلاحية رفع الملفات».

**The demo's old values, by page** (read before the deploy, numbers only):

| Page | Values that name nothing in their list |
|---|---|
| Qualifications (HR.Core) | 999 of 999 (`SEC`, `UNI`, `MSC`); right at once when this release adds the three codes |
| Employment records, the position's code | 647 of 647 |
| Legal cases, the assignee | 5 of 5 |
| Complaints, the investigator / the protected reporter | 25 of 25 / 4 of 4 |
| Findings that carry an audit's number | 15 |
| Tickets, devices, permissions, receipts, commencements, deductions, payroll alerts | none |

**The new year:** the demo's funded positions are all of the budget of 2026, so a requisition for 2027 finds no position until the year's positions are made.

## What was built

- **P1 — one declaration.** `[HrLookup]` and `[HrReference]` on a field say what it holds. The picker, what it follows and the server's check
  (`PickedValueFilter`) all read them.
- **P2 — the thirty-two typed ids** are pickers, uploads, or gone. The complaint's rules tell the reporter from the investigator by both their ids.
- **P3 — the twenty-one typed codes** come from their lists; the reference's page holds four kinds, and the first own code brings the national rows with it.
- **P4 — fields that follow another:** the unit, the contract, the position, the card and the grade of a chosen person or unit. Lists are whole up to 500 and say so
  when they are cut.
- **P5 — refusals and limits:** every refusal is shown and in Arabic, and starts with the field's name; years, dates and amounts have their limits at the field. Two dead
  forms of the workforce plan work.
- **P6 — the guard** reads 732 forms and 2,250 fields, with sixteen exceptions, each with its reason, and no ceiling list.
- **P7 — AC-UX-85a..f** on a table of every converted form; a review and its fixes.

**What the two reviews changed.** The independent review had twelve findings (two important, no leak, no money moved). Ten are repaired, with a test where a rule is
concerned:

- an old position's code without a unit was emptied by the next save;
- a picker's refusal was printed twice;
- four forms of logistics lost their refusals' window;
- an old course's name was lost when a plan was saved;
- the reference's API could still change a national row or stop a code in use;
- eleven labels were not tied to their field;
- a complaint outside the first page disappeared from its inquiry's form;
- an agency's type named by the system's Arabic word was offered and then refused;
- two links of the services' map were missing;
- two lists of documents were behind the code.

One is as the prompt says (the contract chosen at once on an edit, above); one is on the deferred list. The reference check of AC-UX-85 corrected sixteen lines of the class.

## Where this prompt departed from the plan, with the outcome

- The plan file absent: the prompt was the specification.
- **Thirty-two typed ids, not twenty-two, and twenty-one typed codes:** the recount over every view found no other.
- **No «user» picker:** a person is an employee; the old login ids are still shown by name.
- **No list of audits:** the field left both forms of a finding.
- **A contract has no number:** it is offered by its type, its state and its start, among the employee's own.
- **The condition of a regime change is the server's:** the form no longer asks for it.
- **D-85-3 one step finer:** ended values stay while unchanged; values that name nothing are replaced.
- **The ninety older pickers are untouched** and on the deferred list.
- **The reference's page** manages four kinds, in the pilot's agency too.
- **Cut lists, silent refusals and English sentences** have one central repair each.
- **Filters:** only the typed ids and codes were converted.
- No migration, no baseline report; no evidence committed.

Three things of the prompt's list of tests have other names: one class (`Ux085CorePostgresTests`) holds HR.Core's three PostgreSQL parts; the picker's own tests stand in
`Ux085PickedValueSourceTests` and `Ux085FieldSentenceTests`; the stored text of the days off was already held letter for letter by `Pay054FrameworkHttpTests`.

## The older tests adapted

- The tests that named a unit, a contract or a person of their own now name one that exists, through `FakePickedValues` or the seed.
- A rule that moved from an action to its model (a period that ends before it starts) is asked of the model.
- **Seven older acceptance classes broke with the calendar on 2027-01-01,** on `main` too: they asked for the vacant positions of «this year», and the seed's are of 2026. They name
  the seed's year now.
- **`AcMov72d`** moved an employee from a unit that was not his own; it reads his unit now, and still expects the refusal for his ended service.
- **`AcSep64` broke with the calendar as well** (CI's first run): an opening file of leave takes this year or last year, and in January its leaver's effective date falls in last year.
  The class now prefers a month whose leaver leaves in the open year, and gives the file a year it accepts. **Until 15 January no such month exists:** the class then proves the
  leave of the effective year alone, by the branch its assertion already had; the days carried from the year before are proved again from that date.
- **Entity Framework's limit of twenty internal providers in one process** turned four tests of `Hcm027` red in CI: the new classes changed the order, and that class came late.
  `SharedEfProviders` opens the kinds the tests share before any test, so the order no longer decides. Nothing of the product changed.

No assertion was weakened.

## Defects seen, for later plans

- A grade that an offer, a competition's line or a plan's goal carries is not counted when somebody stops it.
- The reference's API adds an agency's first code without the national rows; the page does not.
- With several agencies on one server, the default agency's stop of a code reaches those that read the national rows.

## Verified before the push

On the release branch, on the development machine:

| Check | Result |
|---|---|
| The whole solution, Release, warnings as errors | 0 errors, 0 warnings |
| The unit suite, whole | 9,249 of 9,249 |
| The architecture project, with the guard | 526 of 526 |
| Integration tests without a database server, as CI runs them | 760 passed, 4 skipped (they need a broker, a scanner or a flag of their own) |
| Integration tests on PostgreSQL, as CI runs them | 561 passed, 1 skipped (it needs the migrator's image) |
| Restore in locked mode, the format check, the scan for known vulnerabilities, as CI runs them | passed |
| Gitleaks, actionlint, forbidden files, non-production data | passed |

**On one production-like stack** (ten services and the migrator built from this branch; Dev.Analytics, HR.Health, File.Storage, Records.Archive and the gateway from
older images, so CI proves those): AC-UX-85a to f passed, and so did the older scenarios that post what changed (`AcMov72ConflictGateTests`, a transfer of
`AcIam50`, a device and a permission of `AcSep62`, and one class that uses a vacant position).

Four scenarios needed a second run:

- **`AcMov72d` and 85e** were faults of the tests: a unit that was not the employee's, and a person who could belong to the same branch.
- **85a** opened a list before its only option had been chosen: the test waits for the list now.
- **85d** passed, but a picture of the page showed that a closed field said nothing. Its sentence was in the page and hidden by the picker's library. The shared style
  shows it now, and the scenario reads only what a person can see. That style was copied into the running containers and a to e were run again; 85f's
  form was looked at by hand. No image with the style was built here: CI's run is its proof.

## For the plans after

1. **All:** a new field is four lines (`docs/UX_002_VERIFICATION.md`); the guard names the one that is missing.
2. **PLAN-86:** the lists' filters: `<hr-picker name="…" lookup="…">` works outside a model; `HrOptionList` says when a list is cut.
3. **PLAN-87:** the lookups take `inService`, `asOf`, `ofEmployee`, `under`; a caller who sends none gets the answer he got before.
4. **PLAN-88:** `parentCode` of a coding policy is an exception of the guard by name; take it out with the field.
5. **PLAN-83:** `PickedValueFilter` refuses when its source is silent: a new service needs `AddHrCorePickedValues`, the scope `hr-core.lookup` and a row in the services' map.
