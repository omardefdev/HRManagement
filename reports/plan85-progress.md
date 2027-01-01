# PLAN-85 — progress

Started (UTC): 2026-12-31T22:27:43Z

## Status

| Phase | State |
|---|---|
| P0 — start | done |
| P1 — the contract | done |
| P2 — the 32 ids | done |
| P3 — the 21 codes | done |
| P4 — what follows, and whole lists | done |
| P5 — limits, and refusals that are said | done |
| P6 — the guard | done |
| P7 — the acceptance class, the older tests, the review, the stack | done |
| P8 | the checks before the push are done; the push is next |

**Next step:** the checks of P-15 passed on the release branch. Push `release/plan-85`, the PR, the demo beside CI, the merge when green. What happens after the
push is in `artifacts/plan85/after-push.md`, not here.

## P7 — what stands

- `AcUx85GuardedInputTests` (a to f) on a table of every converted form, group `input` of the job `prodlike-identity`; `AcUx85VpsChecks`.
- The integration tests: `Ux085CorePostgresTests` holds the three PostgreSQL parts that P-15 names for HR.Core; `Ux085ServiceListsPostgresTests`;
  `Ux085SilentHrCoreTests`. 32 of 32.
- **The reference check** corrected sixteen lines of the class and found no defect of the product.
- **The review** had twelve findings (two important, no leak, no money moved): ten repaired, one is as P-10 says (the only contract chosen at once on an edit),
  one on the deferred list (a grade's use in offers, lines and goals).
- **The calendar broke seven older acceptance classes on 2027-01-01,** on `main` too: `vacant-positions` without a year means this year, and the seed's
  positions are of 2026. They name the seed's year now.
- **The stack** (ten services and the migrator built from this branch, the other five images older): the older scenarios (`AcMov72ConflictGateTests`, `AcIam50` e,
  `AcSep62` e, `AcMov27`) and AC-UX-85 a to f pass. `AcMov72d` named a unit that is not the employee's own, and 85e a person who may be of the branch: both
  tests repaired.
- **Found on the pictures of the stack:** a picker with nothing chosen showed no words at all, so a closed one never said «اختر الموظف أولاً» (the library hides the
  sentence beside an empty choice), and the chosen text touched the field's edge. Repaired in `syrian-theme.css`; 85d now reads what is seen, not what is
  written in the markup. The repaired style was put into the running containers and a to e run again; the images with it are CI's to prove.
- The class takes 4 minutes: the limits of `prodlike-identity` stay 66 and 91.
- The unit suite whole, alone: 9,245 of 9,249; the four were a moved rule, a row of an inventory and two lines of the class, repaired and passed. The
  architecture project: 526 of 526. The PostgreSQL half of the integration suite: 555 passed, 1 skipped (as before). The whole solution in Release with
  warnings as errors: 0 errors.

## P6 — what stands

- `InputFieldScanner` reads 732 forms with 2,250 fields (each view, the parts it holds, the action behind it, the binder's own rule of prefixes) and finds the
  eight defects of P-13; `InputFieldGuardTests` refuses them, `GuardSelfTests.InputFields.cs` plants each one beside the same form put right.
- One rule more than the prompt's words: a *typed* field whose name ends with «Code» and that declares nothing is a finding too. «Code» alone, the code a
  page defines, is one exception with its reason.
- Sixteen exceptions, ten shared parts whose page says where the form goes. An exception that covers nothing any more fails.
- What it found and is repaired: the vacancy form that nothing opens (`TalentMarketplace/Create`, its post only led elsewhere) is gone; the files' batch
  question has a limit of its own name.
- The older `<select data-hr-picker>` fields that declare nothing (the ninety of P-6) are not findings: their forms check the scope, and the deferred list
  says so. One that does declare must offer what it declares.

## P5 — what stands

- The framework's own sentences are Arabic and name the field (`HrFieldSentences`, by `PostConfigure<MvcOptions>`); a sentence that a model writes stays.
- A refusal with no place on the page is said above it (the shared layout and its `_HrUnsaidRefusals`, `RefusalsShown`): only for a form that was posted.
- `[HrYear]` (2000 to five years ahead), `[HrDateNotBefore]` and `[Range]` stand on the models; `HrInputLimitsTagHelper` writes them at the field, and
  `shared-ui.js` moves a last day's minimum with its first day.
- The employee's form reads a national number as the agency's file does (`ImportNationalId.Typed`: Arabic digits too), refuses a taken one at its field, and
  the dates by the file's rules (`EmployeeDateRules`); so do the hire of a winner and an application that HR enters. An old number or date stays while
  nobody changes it.
- No label of a form says «معرّف». Two views that no action opens are gone (`PaymentBatches/Create`, `TrainingResults/Create`).
- Tried in headless Chromium: `artifacts/plan85/js/dates.html`.

## P4 — what stands

- A transfer and a loan: the source unit is the employee's own (read again at the save), the target another one, the regime one the matrix allows him, the
  condition the server's. A pending transfer corrected to another employee takes that employee's unit and present regime.
- The record's position is one of its unit; a pay change's grade is one of a scale in force on its first day (`PayGradesInForce`: the list and the command read
  it); a permission's card is a live one; a plan's goal names a job (whose grade it takes) or a grade.
- `HrOptionList` (whole up to 500, «القائمة تعرض أول 500» beyond; the newest fifty runs say «آخر 50 تشغيلاً») and its tag helper (a search box from fifteen
  options). `LookupMaxPageSize` is left to the lookups. The long drop-downs of people and units became pickers.
- `AuthUsers/Edit` reads the posted roles, not the first fifty by name, and refuses an id that is no role.
- The picker keeps the order the server gives; the vacant positions say when there are more (`X-Has-More`, the answer's shape unchanged).
- Tried in headless Chromium: `artifacts/plan85/js/h.html`, `p4.html`.

## P3 — what stands

- From the reference: the offer's grade (on the start date), a competition line's, a plan goal's; a qualification's code; a framework's currency.
- From the service's own list: `EmploymentRecordStatuses`, `StatusChoices`, `DeductionTypeChoices`, the seven days off, the three filters.
- A course's row keeps its code whatever is posted; the pages print the reference's name with the code beside it.
- The reference's page: four kinds, the agency's own rows in the default agency, the first own code with the national rows (one transaction), the counts of
  what uses a qualification, the list of undefined codes for qualifications too; the demo's patch with `SEC`, `UNI`, `MSC`.

## P2 — what stands

- Thirty-one of the thirty-two fields; `TargetLegalRegimeId` of a transfer goes with P-10 (P4). The commencement's and the probation's contract (P-10) is done
  here, in the same pass: `EmployeeContractRule` in the commands, the pickers in both forms.
- The table of the declarations: `tests/architecture/picked-fields.txt`, equal to the code's own (`PickedFieldTableTests`).
- `HrPersonName` and `display-names.js`: employee, then the gateway's user, then «قيمة قديمة»; an id an answer lacks reads «غير متاح».
- The complaint: `ComplaintActor` (both ids); a test per case (`Ux085ComplaintProtectionTests`).
- The courses: `TrainingCourseList` (both shapes read), `CourseChoices`; an approved nomination leaves its plan's list alone, and the plan's page lists it.
- Eleven rows left `entity-binding-allowlist/`; the two of `AccessPermissions` leave with its form.

## P1 — what stands

- `SharedKernel/Input`: `[HrReference]`, `[HrLookup]`, `[HrDateNotBefore]`. `ServiceDefaults/Input`: the slots, the filter (order -2500, five seconds), the
  sources, `FormRefusal`, `KeepPicked`, `PickedCondition`. One registration in a service: `AddHrCorePickedValues(configuration)`; HR.Core has its own source.
- HR.Core's lists by addition (`inService`, `Fresh`, `ofEmployee`, `Above`, `asOf`, `includeEnded`, `funded-positions`, `regime-transitions`); HR.Contracts'
  `api/lookup/contracts`; IDCard's `api/lookup/issued-cards`.
- «In force» by days in the provider, the import's template, Payroll's grade check and a requisition's minimum qualification.
- `<hr-picker>`, `<hr-name-picker>`, one script `ui.initPicker`; tried in headless Chromium against made-up answers (`artifacts/plan85/js/h.html`).
- The inspection's lead inspector, end to end (`Ux085InspectionFormHttpTests`).
- The tests' double: `HRManagement.TestSupport.FakePickedValues`.

## P0 — what was read

- Preconditions pass: no other session of this project works (PLAN-82's is idle); PR #91's merge is `origin/main` (`42613054`); `ssh hrm-vps` answers;
  the owner account is signed in with `gh` (the active account cannot push: a token per command). The plan file and UX-005 are not in the tree: the
  prompt is the specification.
- The tree held two uncommitted edits of an earlier session, both of this plan's list: the register's rows of PLAN-81 and PLAN-82 (approved by the owner)
  and their «Done» lines in the deferred list. They are the first commit.
- `main`'s last scheduled `ci` run (2026-12-31) is green: no fix PR.
- The machine: on battery at 58 % at the start, 7.7 GB free on the disk (15 GB are needed before the images, P-2), load 2.
- **The recount** (`artifacts/plan85/recount.py`, 99 text fields by name): nothing beyond P-7 and P-9. `LegalReferrals.ReferredTo` is the name of an authority,
  `CodePolicies.parentCode` is PLAN-88's.

## The demo before this plan (read-only, numbers only)

Running tag `5f709ad3fafd` (a commit of `origin/main`), 25 GB free. Employees 500.

| Page | Values that name nothing in their list |
|---|---|
| Qualifications (HR.Core) | 999 of 999: `SEC` 500, `UNI` 333, `MSC` 166 — right at once when the demo's patch adds the three codes |
| Employment records, position's code | 647 of 647 name no funded position |
| Permissions, devices (IT.Infra) | 0 of 200, 0 of 200 |
| Tickets, reporter / assignee (IT.Infra) | 0 of 100, 0 of 75 |
| Legal cases, assignee (Compliance) | 5 of 5 |
| Complaints, assignee / protected reporter (Compliance) | 25 of 25, 4 of 4 (corrected after the deploy: the first count took distinct values) |
| Findings with an audit's id (Compliance) | 15 rows carry one |
| Payroll alerts, owner | none set |
| Receipts, receiver (Admin.Logistics) | 0 of 40 |
| Commencements, notifier (HR.Contracts) | 0 of 100 |
| Deductions, type (Payroll) | 500 rows, each a code of `DeductionTypes` (10 codes); none a system's word, none free text |

## Decisions

- **An optional field is not filled by itself.** P-4 says that a single option that fits is chosen at once. For a field that may stay empty (a
  transfer's target regime, a record's position) that would write something nobody chose, so it is done for required fields, and where P-10 names it.

- **The picked values have a client of their own** (`HrCorePickedValues`), beside `HrCoreLookup`: its addresses hold what a user chose, so it writes no
  request log, and its breaker is not tripped by a table's names.
- **`Above` is a member beside a unit's `Sublabel`,** not a change of it: today's callers get today's answer.
- **A field checked by its action** (a contract, a position, a card): the filter compares it with the field it must differ from, and asks nobody.
- **A requisition's stored qualification** that has ended stays in its list, marked, and is accepted while unchanged (D-85-3).

- **The complaint's refusal is neutral:** «لا يمكن تعيين هذا الموظف محققاً في هذه الشكوى (فصل واجبات).» The old sentence told whoever assigned that the employee
  he had chosen is the protected reporter.
- **A receipt's old receiver** that is a login's id gives a branch's user the scope's refusal when it is posted unchanged, as `employeeId` does.
- **A chosen course that was archived or is gone** stays chosen and marked; only an added one is refused.
- **An offer's grade is checked on its start date;** the position's own grade passes unchanged even when it has ended.
- **An ended qualification code is not «undefined»:** it was right when it was written, and adding it again would be refused.
- **`active` is offered once in the history's filter** and compared without the case: the employee's history writes `Active`, a record's `active`.
- **The inbox's filter compares the record's type,** no longer a word in the title: `WorkInboxItem.EntityType` is a new member, no column.
- **An agency's own name wins** over the copied national row of the same code, when that code is the one it adds first.
- **Bringing a code back clears its last day,** as before this plan.
- **The system's deductions are refused ignoring the case,** because the engine compares them so; a type an agency named by such a word is not offered.

- **A transfer without a target regime has no condition;** the posted one is read by nobody.
- **The pay change's check is exactly its list:** one grade per code, the latest scale's.
- **A permission's stored card passes unchanged** though it is dead; the form reads the card's holder again, no page posts it.
- **Clearing a goal's job leaves a grade that was chosen;** only a grade the job brought goes with it.
- **The note of a cut list shows only when it is cut.** Filters by run offer the newest fifty; forms that choose a run (posted, reviewable) offer them all.
- **A record's present value stays in its list** when it was archived, cancelled or stopped since (a course's provider, a complaint, a salary scale, a contract).
- **«The unit follows the branch»** is the position's form and the requisition's; no third form was found.
- **A list's filter gets neither the box nor a date's minimum:** what it cannot read it leaves out, as before.
- **Wider year ranges that a model already had stay.**
- **The public careers form is unchanged:** a candidate's number has its own rule there.
- **The facts of a policy's simulation, a KPI's value and a pay adjustment's amount get no limit:** each may be negative or of any size.
- **The approval page's fact labels stay** («معرّف …»): they name raw facts of a record, not a field to fill.
- **`Employees/Index`'s filter is left alone** (PLAN-86's); `DistributionPlanForm.TransferRequestId` is accepted by its action and shown by no page.

## Defects found on the way, and fixed

- A pending transfer corrected to another employee kept the first one's regime and condition.
- A role past the fiftieth by name was passed over without a word.
- A plan's goal could name one job and another job's grade, or nothing at all.

- An edit of a legal case put its status back to the first one (the form does not carry it).
- No device could be created from its page: the form lacked the number the server gives, and the entity required it.
- «إضافة هدف» and «اعتماد الخطة» of a workforce plan were dead forms (their names carry a prefix no parameter had), and answered in English.
- A refused leave, advance or commencement said «تعذر إتمام العملية» in place of its reason (`CommandRefusal`).
- `SecondmentRequest` was named «طلب ندب» in the shared table of types and «طلب انتداب» in its own module: one name now, its module's.
- The upload's refusal was written in a line that is hidden while no file is chosen.
- `/Dashboards` of Dev.Analytics answered 500 to everyone (on `main` too): its action gave a tuple of lists where the view asked for read-only ones.

## Notes for the runs

- Builds: `artifacts/plan85/b.sh <csproj> <log>` — a compiler server of this task's own (the shared one held stale Razor state and may be another project's).
- Tests: `artifacts/plan85/t.sh <u|i|a|e> <filter> <log>`; database tests need `RUN_TESTCONTAINERS=true` (the script sets it).
  `bg.sh` is the same without the limit of 285 s, for the background: the demo's start-up tests (`Ux084`) need it.
- The whole suites run as CI runs them, `artifacts/plan85/suites.sh`: the unit suite, then the integration suite in two processes. In one process it passes
  Entity Framework's limit of twenty internal providers and fails in classes that are right.
- `Sep063RehireRulesTests` fails under load (its harness times out) and passes alone.

## Open issues

(none)

## Stood still

(nothing)
