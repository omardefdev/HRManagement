# Wave 2A — steps deferred to the wave's end (PLAN-83)

Each plan of wave 2A runs in the build-phase form (owner, 2026-12-17): what that form skips and must still happen once is listed here,
one section per plan, for PLAN-83 to do once for the wave.

## PLAN-75 — a governed disciplinary decision (ER-A)

1. **The older server checks** (PLAN-36..74) and **the picture's baseline and comparison** after PLAN-75's deploy: not run since
   PLAN-73's deploy (PLAN-74 ran them on 2026-12-19; PLAN-75 ran only its own four checks, `AcEr75VpsChecks.cs`, and the smoke).
   `AcWf46VpsChecks.cs`' warning check changed meaning (a decision with no closed inquiry is refused, nothing written) and
   `AcWf43VpsChecks.cs` lists the two new distinct-approver codes: both run then for the first time.
2. **`docs/HCM_006_EMPLOYEE_RELATIONS.md`**: the disciplinary flow as built (inquiry, chains by penalty, notification, window,
   finality, appeal), its states and the two roles.
3. **`docs/SOD_MATRIX.md`**: the creator, the submitter and the investigator never approve; nobody who took part decides the
   appeal; the investigator and the final authority as roles; the dismissal's legal review (hr-admin until a legal officer's role).
4. **FUN-004's documents**: the journey (an inquiry before a decision, the notification, the appeal), the exception paths (late
   appeal, refusal to receive with two witnesses, a participant refused, an expedited execution), the verification and the UAT pack
   (U5 and U6 describe the old appeal flag).
5. **The evidence lines of the cards FUN-004, HCM-006 and WF-001** (`docs/completion-backlog/`), naming AC-ER-75 and the PR's run.
6. **`docs/EVENT_PUBLISHER_INVENTORY.md` consumers**: `IDisciplinaryAppealDecided` has no consumer until PLAN-76; its row and
   `docs/rel-compat/event-schema-inventory.json` (consumers: none) to be completed when PLAN-76 consumes it.
   **Done in PLAN-76** (four consumers, both inventories and the mesh audit updated).
7. **Owner setup (PLAN-82)**: give `er-investigator` and `er-decision-authority` to people in every agency, each investigator with
   his `employee_id`; a request whose step has no holder waits in the inbox (no service knows who holds a role).
8. **The decisions approved before PLAN-75** on the demo (listed for the owner in PLAN-75's after-push notes): decided by the owner;
   nothing was reopened or changed.

## PLAN-76 — the legal ladder of sanctions and its effects (ER-B)

1. **The older server checks** (PLAN-36..75) and **the picture's baseline and comparison** after PLAN-76's deploy: PLAN-76 ran only its own
   four checks (`AcEr76VpsChecks.cs`) and the smoke. `AcWf46VpsChecks.cs`' warning check no longer posts a type (the inquiry's refusal is
   still what it reads): it runs then for the first time in this form.
2. **`docs/HCM_006_EMPLOYEE_RELATIONS.md`**: the catalogue of sanctions and its three people, the certification gate, the typed decision
   and its frozen effect, the effects in each service, the compensation after an appeal, erasure.
3. **FUN-004's documents**: the journey (the catalogue before a decision; the effect in pay, status, promotion and archive), the exception
   paths (a type with an effect on an uncertified source, an employee with no service regime, a manual lift refused, an appeal arriving
   before the effect), the verification and the UAT pack.
4. **The evidence lines of the cards FUN-004, HCM-006, PAY-001 and ARC-001** (`docs/completion-backlog/`), naming AC-ER-76 and the PR's run.
5. **The limits recorded by PLAN-76** (for PAY-E or the owner): an installment and a suspension's unpaid days are priced once, from the base
   on the effect's day; the monthly cap is kept when the installments are scheduled, not when a run takes them (an installment whose month
   had no run is taken by the next run beside that month's own); a refund whose applying run is cancelled afterwards leaves the installment
   free again beside its refund (the next run shows both, their sum zero); an appeal asks no kind of effect the original did not carry and
   no more of one than the original asked (a substitute's suspension, block or installments beyond the original's are not applied); where
   two suspensions overlap the first prices the shared days, so when an appeal later revokes the first the shared days go unpriced (never
   twice); an employee who was not in service on the effect's day (on leave, for instance) is not suspended by HR.Core, while Payroll still
   prices the suspension's unpaid days; the raise's block is stored and applied nowhere (PAY-E), with the other constant 22 of the
   unpaid-leave handler.
6. **A second persona with `er-decision-authority`**, so that a suspension lifted by an appeal can be proved in the browser (one persona holds
   the role, takes the last step of every major chain and so can never decide its appeal; the lift is proved on PostgreSQL,
   `Er076SanctionEffectsPostgresTests`).
7. **The receipt line's replacement** by the schedule: Payroll's zero line `DisciplinaryAction-{id}` stays because older classes, a server
   check and PLAN-61's repair read it; once they read the schedule instead, it can go.
8. **The certification of the legal text** (owner): every `certifiedTextHash` of the legislation register is a placeholder, so a real
   agency can publish only types without an effect until the owner certifies the text, or signs a dated STR-002 exception linked to a
   control of the `discipline` domain (the catalog has none yet: Law 50's active exception is about the civil-service regime and grounds no
   sanction) and the type cites it. The lab catalogue (Demo and Acceptance profiles only) is not the law.
10. **The catalogue's review and an edit at the same time**: an edit sends a reviewed or certified version back to a draft, but a review
    posted from a page opened before an editor's change still passes — the review names no state of the types it saw. A stamp of the
    version, carried by the review's form and checked at the post (ER-D).
9. **Owner setup (PLAN-82)**: who certifies the catalogue in each agency (a holder of `er-decision-authority` until ER-D's legal officer).

## PLAN-77 — the card's journey from its request to its delivery and its replacement (IDA-C)

1. **The older server checks** (PLAN-36..76) and **the picture's baseline and comparison** after PLAN-77's deploy: PLAN-77 ran only its own
   four checks (`AcIda77VpsChecks.cs`) and the smoke. Two older checks were adapted and run then for the first time in this form:
   `AcOps38VpsDemoDefectChecks.cs` (hradmin's card is processed from its seeded-approved request with a chosen design, as a replacement of
   the employee's active card when he holds one) and `AcWf46VpsChecks.cs` (the card is for the demo's first active employee, a
   replacement of his active card when he holds one; the withdrawn request is then cancelled with its reason).
2. **FUN-005's documents**: `docs/FUN_005_JOURNEY_MATRIX.md`, `docs/FUN_005_RECONCILIATION_CHECKLIST.md`, `docs/FUN_005_VERIFICATION.md`
   (the one door, the design chosen on the request's page, the steps by state, the urgent report's deadline and list, the expiry job, the
   cancellation with a reason, the hire's identity item by hand), `docs/HIRE_ONBOARDING_GUIDE.md` (the card completes the identity item;
   where none is issued, a management approver completes it on the checklist page), and the UAT pack's U1, U3 and U5.
3. **The evidence lines of the cards FUN-005, FUN-001 and COD-001** (`docs/completion-backlog/`), naming AC-IDA-77 and the PR's run.
4. **A browser journey of the card's buttons** (the acceptance class posts every form its page renders, which proves the buttons exist and
   work; a browser tour would prove they are visible and usable at the page's sizes).
5. **The hire helper's test-only step** (`AcHcm29HireContractTests.CompleteThroughTheSagaAsync` completes the checklist by SQL): the product
   can now complete the identity item (a card's issue, or the manual completion), so that part of the step can be replaced; the other items
   keep it until their own plans.
6. **`ICardRevoked` has no consumer** (IDA-I: doors, verification and printing), and **a separation's compensation gives a card back with
   no message** (its saga tells every party; a consumer of the card's state would need a message for it too).
7. **Rules as built that wait for the owner's word** (they are in `reports/plan77-final-report.md`): «in service» for a card admits an
   employee whose appointment is still being completed (PendingActivation), not only Active, OnLeave and Seconded — a recruitment hire is
   PendingActivation until the hire its card completes; the duplicates' rule (the newest stays); the 60 months for a design with no days;
   the urgent deadline of 4 hours.
8. **The cards' import (PLAN-82)**: a card an agency already holds comes in by the import, never by a request; until then an employee who was
   there before the system gets an ordinary request.

## PLAN-78 — the medical decision and its effect on employment (TBH-A)

1. **The older server checks** (PLAN-36..77) and **the picture's baseline and comparison** after PLAN-78's deploy: PLAN-78 ran only its own
   four checks (`AcTbh78VpsChecks.cs`) and the smoke.
2. **FUN-004's documents**: `docs/FUN_004_JOURNEY_MATRIX.md`, `docs/FUN_004_RECONCILIATION_CHECKLIST.md`, `docs/FUN_004_VERIFICATION.md`
   (the consent as a record with its document, the override and its review, the committee, its quorum and the director, the requests in
   HR.Movements and Payroll, the revision), the UAT pack (U2), and **the consent's section of `docs/PRV_001_DPIA_HEALTH.md`**.
3. **The evidence lines of the cards FUN-004, HCM-TBH and PRV-001** (`docs/completion-backlog/`), naming AC-TBH-78 and the PR's run.
4. **The rows of this plan's decisions** (D-TBH-1, D-TBH-2, D-TBH-3, D-78-1, D-78-2) in `docs/OWNER_DECISIONS_REGISTER.md`, with the rules as
   built that wait for the owner's word (`reports/plan78-final-report.md`).
5. **A browser journey of the buttons** of the consent, the override's review, the committee's formation, the attendance, the closing, the
   approval and the revision, of the assignment request and of the compensation request (the acceptance class posts every form its page
   renders).
6. **Dropping the four old consent columns** of `MedicalRecords` (`ConsentGivenAt`, `ConsentPurpose`, `ConsentExpiresAt`,
   `ConsentWithdrawnAt`): left in the database so the previous release still reads a record after a rollback; unread and unwritten since.
7. **Removing `MedicalCompensationDefaultAmount`** from the pay framework: every certified version's hash covers it, so it needs a new hash
   schema of the framework; until then it stays stored and hashed, and nothing reads it for an amount.
8. **The removed consumer's queue** (Payroll's queue of `IMedicalRecommendationIssued`) on any other broker that exists: removed on the demo
   after the deploy (P-14); elsewhere it keeps every single recommendation for ever until it is deleted.
9. **A committee's closing** (`MedicalCommittee.ClosedAt`): the field exists and a closed committee cannot sit, but no page closes one yet;
   the director removes its members instead.


## PLAN-79 — health data privacy and the record's integrity (TBH-B)

1. **The older server checks** (PLAN-36..78) and **the picture's baseline and comparison** after PLAN-79's deploy: PLAN-79 ran only its own
   four checks (`AcTbh79VpsChecks.cs`) and the smoke.
2. **`docs/PRV_001_DPIA_HEALTH.md`**: which fields are encrypted (ClinicalDataCatalog's clinical fields), by which ring (hr-health-web's own,
   the `dp_hr_health` volume, purpose `HR.Health.Clinical.v1`), the protection of the existing values at the start and the canary that refuses
   a start over data the ring cannot read; the consent's purpose and withdrawal reason left in clear as administrative evidence.
3. **FUN-004's documents** (`docs/FUN_004_JOURNEY_MATRIX.md`, `docs/FUN_004_RECONCILIATION_CHECKLIST.md`, `docs/FUN_004_VERIFICATION.md`: the
   clinical policy on the checks, the status entries and the retirement files, the accident's medical description, the branch scope, the
   cancellation in place of the delete, one active card per provider) and **the UAT pack** (U1 on the right role: the clinician, not
   `a-health`).
4. **The evidence lines of the cards FUN-004, PRV-001 and SOV-003** (`docs/completion-backlog/`), naming AC-TBH-79 and the PR's run.
5. **The rows of this plan's decisions** (D-TBH-4, D-79-1, D-79-2) in `docs/OWNER_DECISIONS_REGISTER.md`, with the rules as built that wait for
   the owner's word (`reports/plan79-final-report.md`).
6. **A browser journey of the buttons**: the medical description's page, the cancellations, the card's lifecycle (suspend with a reason,
   renew, activate again), the menu as each role sees it (the acceptance class posts every form its page renders).
7. **Removing the two deprecated members** `IMedicalDecisionIssued.Notes` and `IMedicalRecommendationIssued.Details` after their window
   (DEP-2026-004, DEP-2026-005: earliest 2027.Q2.1), as a major change of the two contracts.
8. **The copies the scrub did not rewrite** (P-8): the `AuditLogs` rows of HR.Core, HR.Contracts and Records.Archive that recorded a changed
   reason, note or title, Records.Archive's export files that carried a title, and HR.Health's own audit rows of the fields that were not yet
   redacted — counted on the demo before the deploy (`artifacts/plan79/after-push.md`); their retention is ARC-B/ARC-C's.
9. **Scope as a property of any role** (IAM-H): a branch's clinician is restricted only by holding `branch-manager` with his unit, which
   also opens HR.Core's branch pages to him.
10. **The protector's holder is one per process** (`ClinicalFieldProtection`): enough for one host per process; a test process that started
    two HR.Health hosts with two rings at once would share the last one set.

## PLAN-80 — the governed training path (TBH-C)

1. **The older server checks** (PLAN-36..79) and **the picture's baseline and comparison** after PLAN-80's deploy: PLAN-80 ran only its own
   four checks (`AcTbh80VpsChecks.cs`) and the smoke.
2. **FUN-004's documents** (`docs/FUN_004_EXCEPTION_PATHS.md`, `docs/FUN_004_JOURNEY_MATRIX.md`, `docs/FUN_004_VERIFICATION.md`: the governed
   path nomination → approval → enrollment → completion, the approver's role, the pass mark and the failure, the register and the public
   verification, the revocation, the archive in place of the delete) and **the UAT pack** (the organiser and the approver as two people).
3. **The privacy register's line for the public page** (PRV): what a stranger sees — the masked name, the course's title, the day, the status —
   and that the full name is read once from HR.Core and never kept.
4. **The evidence lines of the cards FUN-004, HCM-005 and PAY-001** (`docs/completion-backlog/`), naming AC-TBH-80 and the PR's run.
5. **The rows of this plan's decisions** (D-TBH-8, D-TBH-10, D-TBH-11, D-80-1) in `docs/OWNER_DECISIONS_REGISTER.md`, with the rules as built that
   wait for the owner's word (`reports/plan80-final-report.md`).
6. **A browser journey of the buttons**: the nomination's approval and rejection, the direct enrollment with its reason, the mission's review,
   approval by decision and rejection, the revocation, the archive and the restore, each button as each role sees it.
7. **Dropping the old certificate column and table** (`TrainingEnrollments.CertificateNo`, `LearningCertificates`) once no release reads them.
8. **A holder's name for the certificates from before PLAN-80** (their public page shows «غير مسجَّل»), by a one-time lookup in HR.Core.
9. **A message for a revoked certificate**, so that HR.Core's qualification follows the revocation (today it stays).
10. **The training premium's inbox, reference and decision** (TBH-D): `TrainingCompletedConsumer` in Payroll has no inbox and no reference; from
    PLAN-80 it receives one message per certificate, for a pass only.
11. **The three `Code` indexes of HR.Training are unique across agencies** (`TrainingCourses`, `QualificationCodes`, `ELearningCourses`): two
    agencies cannot use one course code.
12. **A mission as an enrollment's basis**: a mission's decision names no course today; the basis is a nomination or a direct enrollment.
13. **HR.Training's branch scope** (IAM-H): its controllers stay «latent» rows of the org-scope list; the two new ones declare their stance.

## PLAN-84 — one vocabulary for the grade, a unit picker that follows its branch, a link to every page (UX-B)

1. **The older server checks** (PLAN-36..80) and **the picture's baseline and comparison** after PLAN-84's deploy: PLAN-84 ran only its own
   four checks (`AcUx84VpsChecks.cs`) and the smoke.
2. **A browser journey of the menus as each role**: the side menus, the portal's cards and the gateway's direct entries, as a central user,
   a branch user, a reader, an employee and each role from outside a door. AC-UX-84 reads them as markup; no screenshot was taken.
3. **The evidence lines of the cards EST-001 and MDM-001** (`docs/completion-backlog/`), naming AC-UX-84 and the PR's run.
4. **The rows of this plan's decisions** (D-84-1..D-84-4, D-COD-6 as built, and the owner's word of 2026-12-28 on the e-learning page and
   the catalogue) in `docs/OWNER_DECISIONS_REGISTER.md`; the plans' package (the plan file, UX-005) was not in the tree, so the «الحالة» of
   G-UX-11..G-UX-14 and G-COD-14 was not written.
5. **The links from before this plan follow their pages' policies**: e.g. the reference page's header «إضافة رمز» for a read-only user;
   HR.Core's full menu for some audiences that pass its door but not every page's policy.
6. **The final disciplinary authority has no link to a catalogue version's page** (he certifies and publishes versions; the list keeps
   `Module.Compliance`): `tests/architecture/navigation-allowlist/compliance.txt` names it.
7. **A module's static files behind its door for an employee** (`/ui/payroll/css|js`, `/ui/hr-training/css|js`): the self-service pages
   of Payroll and HR.Training may render without their module's own assets.
8. **Dates in the reference pickers and in Payroll's check** (PLAN-85): an entry whose end date has passed is still offered, and Payroll's
   check reads «active», not «effective today».
   **Done by PLAN-85:** a code is offered and accepted inside its dates only, in the pickers, in the import's template and in Payroll's check.
9. **G-COD-14**: an agency that adds one code of a kind stops seeing the national entries of that kind.
   **Done by PLAN-85 on the reference's page:** the national rows are copied with the agency's first own code, in one transaction (the API's own
   `POST` is § PLAN-85, item 10).

## PLAN-81 — an archive that can be trusted and searched (ARC-A)

1. **The older server checks** (PLAN-36..84) and **the picture's baseline and comparison** after PLAN-81's deploy: PLAN-81 ran only its own
   five checks (`AcArc81VpsChecks.cs`) and the smoke.
2. **A browser journey of the archive as each role**: the central archivist, a branch's archive clerk, the second person of a link, a contracts
   clerk on «بانتظار الأرشفة». AC-ARC-81 reads the pages as markup; no screenshot was taken.
3. **An export of HR.Contracts, HR.Core, Payroll and Compliance proved on a stack**: until PLAN-81 no container could write its file; the folder
   is there now, and only the archive's inventory was proved.
4. **Deleting an expired export's file** (G-ARC-11, ARC-D): no service does it; the files go with the container.
5. **The evidence lines of the card FUN-006** (`docs/completion-backlog/`), naming AC-ARC-81 and the PR's run; the row FUN-006 of the UAT pack's
   signatures.
6. **The rows of this plan's decisions** (D-81-1, D-81-2, D-81-3) in `docs/OWNER_DECISIONS_REGISTER.md`, with the rules as built that wait for the
   owner's word (`reports/plan81-final-report.md`).
   **Done on 2027-01-01:** the owner approved the rules as built on 2026-12-29, and the rows are written.
7. **The retention's start and the hold on an edit or a delete** (ARC-B); **checking a stored file again**, on demand and by schedule (ARC-C).
8. **An archive clerk without the role `file-storage` cannot upload** (SEC-003): he registers a file another person uploaded.
9. **A confirmation and a job update** are still marked «مؤرشف» by hand: no event archives them.
10. **A hire's transaction can be moved to `Completed` by hand** without its saga (HR.Contracts' transaction page).
11. **A unit changed on HR.Core's employee form publishes no event**, so the archive (as every service with these snapshots) keeps showing the
    employee's items to the old branch until a transfer; an employee who had no unit is asked for again and is found.
12. **`docs/DATABASE_SCHEMA_INVENTORY.json`** was last written before wave 1 and does not list the archive's three new tables; no check reads it.
13. **Two tests that fail by chance**: `AcHcm31CompetitionTests` 31e (a random exam number may make the objecting applicant one of the absent) and
    `HrQuestPdfBootstrap.EnsureInitialized`'s flag, raised before the licence and the fonts are set (two PDF tests side by side).

## PLAN-82 — an agency's own data from Excel (OPS-G)

1. **The older server checks** (PLAN-36..81) and **the picture's baseline and comparison** after PLAN-82's deploy: PLAN-82 ran only its own three
   checks (`AcOps82VpsChecks.cs`) and the smoke.
2. **The funded positions and who holds them, brought in by a file.** An imported employee has a job of the catalogue and a unit, no position: his
   first movement or promotion that asks for a position needs one made on the pages.
3. **The cards people already carry** (PLAN-77's note): an import makes no card request, so an agency that keeps its old cards has them outside the
   system until each is replaced.
4. **The login name of a hire** is still `u_…`; only an imported employee has a name a person can type (`e…`).
5. **A browser journey of the import as each of its people** (the uploader, the second person, the two payroll officers, the directory's officer, the
   HR director). AC-OPS-82 reads the pages as markup and Keycloak's page over HTTP; no screenshot was taken.
6. **The signature of a real reconciliation** is the agency's own act. No agent, script or scenario gives one; the act is proved over HTTP on a made-up
   batch.
7. **The rows of this plan's decisions** (D-82-1, D-82-2, D-82-3 and what was built for D-OPS-3, D-OPS-7 and D-OPS-8) in
   `docs/OWNER_DECISIONS_REGISTER.md`, after the owner's word on the rules as built (`reports/plan82-final-report.md`).
   **Done on 2027-01-01:** the owner approved the rules as built, and the rows are written.
8. **The evidence lines of the plan's cards** in `docs/completion-backlog/`, naming AC-OPS-82 and the PR's run.
9. **A second agency on one installation** (tenancy at G3): the first setup is for the one agency of the deployment (D-OPS-3).

## PLAN-85 — guarded input: nothing typed that can be chosen (UX-C)

1. **The older server checks** (PLAN-36..82) and **the picture's baseline and comparison** after PLAN-85's deploy: PLAN-85 ran only its own checks
   (`AcUx85VpsChecks.cs`) and the smoke.
2. **A browser journey of the forms as each role.** AC-UX-85 drives one form of each kind of picker by the keyboard in Chromium; the others are read as
   markup and posted over HTTP.
3. **The ninety older pickers of employees and units.** Their forms check the caller's branch and not that the record exists or is in force. Declaring
   them makes each of their saves wait for HR.Core's answer.
4. **An upload needs the role `file-storage`** (SEC-003): the proof of representation on a disciplinary action and the receipt of a card are now an
   upload where an id was typed, so the officer who fills them needs it.
5. **The bank's name is typed** for an IBAN whose bank nobody defined; **an `sku`** that the store has never held is typed; **a supply order's
   requester** is a login shown as an employee.
6. **Text areas where people write JSON:** a distribution plan's positions, a salary scale's permissions, vital signs, a family's members and their like.
7. **The rows of D-85-1, D-85-2 and D-85-3** in `docs/OWNER_DECISIONS_REGISTER.md`, after the owner's word on the rules as built
   (`reports/plan85-final-report.md`). The plans' package (the plan file, UX-005, the coding study) was not in the tree, so the «الحالة» of G-UX-17
   and G-COD-14 was not written.
   **The rows: done on 2027-01-01,** after the owner approved every rule as built. The «الحالة» of the two gaps is still not written.
8. **A grade that a competition's line, a plan's goal or an offer carries is not counted** when somebody stops it on the reference's page: the count is
   the one of before PLAN-85 (the catalogue of jobs).
9. **Several agencies on one server** (D-OPS-3): the national rows are the default agency's own, so that agency can stop a code that another agency,
   with no code of its own of that kind, still reads.
10. **The reference's API adds an agency's first code without copying the national rows** (`POST api/reference-data`); the page does. It refuses, as
    the page does, a change of a national row and the stop of a code in use.
11. **A requisition's form offers no position when none is funded for its budget year.** On the demo every position is of 2026, so a requisition of
    2027 finds none until the year's positions are made.
12. **The reference to a position on old employment records:** the demo's 647 records carry a position's code that names no funded position; each is
    marked as an old value and stays while nobody changes it.
13. **A new commencement's start date opens as 01/01/0001** (HR.Contracts, `CommencementRecords/Create`), as it did before PLAN-85: the model's date has no
    first value. Whoever fills the form writes the date over it.
