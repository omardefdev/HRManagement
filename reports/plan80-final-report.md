# PLAN-80 — the governed training path (TBH-C): final report

The plan file `docs/acceptance-plans/PLAN-80-…` was absent (no wave-2A package in the tree): the prompt
(`docs/acceptance-plans/execution/PLAN-80-AGENT-PROMPT.md`) was the specification. Build-phase form: GitHub's CI on the PR is the gate.

## For the owner

**Nothing to run.** What only you can decide — the rules as built, for your word:

1. **The administrator stays in the approval policy**, as in every module (`HrTraining.Approve` = `hr-admin`, `hr-training-approver`), and
   the same-person rules hold for him too. Taking him out outside demo mode is one line of configuration
   (`Authorization:AdminExcludedPolicies`).
2. **One open enrollment (Enrolled, Attended) per employee and course**, so a course can be taken again after it was completed or failed.
3. **A direct enrollment is the approver's, with a written reason**; the organiser nominates.
4. **The three same-person rules:** a nomination is decided by someone who did not make it; a plan is approved by someone who neither
   created it nor last edited it; a mission is approved or rejected by someone who neither created it nor reviewed it (its creator may review
   his own). A row from before the plan, whose maker is no user of the platform, passes.
5. **A mission in two steps:** the organiser reviews, the approver approves with the administrative decision's number and day (the day not
   after today) — or rejects with a reason, which is final.
6. **The mission allowance is off** (`Training:Missions:AllowancesEnabled`, set in no environment): Payroll writes nothing for a mission —
   not even the zero-amount row it wrote before. Turned on, one flat amount per mission (the configuration's `MissionAllowanceAmount`) whose
   message carries its decision; **nothing is paid for a mission approved while it was off.** The training premium's handler is as it was.
7. **The pass mark is 60 where a course sets none**; a failure records the result and publishes nothing.
8. **Certificates from before the plan** got new random codes; their public page shows no name («غير مسجَّل»); none was revoked; their old
   numbers verify only through the staff's API.
9. **The public page** shows the masked name, the course's title as it was at the issue, the day and the status; 20 requests a minute per
   address. **A revoked certificate's qualification stays in HR.Core** (no message for a revocation yet).
10. **The archive:** a course, an e-learning course, a qualification code and a provider are archived and can be restored; nothing of
    training is deleted.

**What the demo's list asks of you:** see «The demo» below — the certificates below 60 that only you or the approver may revoke, and the
approved nominations that never had an enrollment.

## Every action of HR.Training — policy before → after

`W` = `HrTraining.Write` (hr-admin, hr-training); `A` = `HrTraining.Approve` — before: hr-admin, hr-training; **after: hr-admin,
hr-training-approver**; `M` = the module's door (before: hr-admin, hr-training; after: + hr-training-approver).

| Controller | Action | Before | After | The organiser keeps |
|---|---|---|---|---|
| TrainingNominations | Create | W (NominatedBy from the form) | W (NominatedBy = the session) | yes |
| TrainingNominations | Approve, Reject | A (hr-training passed) | **A**, not by its nominator; Approve enrolls through the service | **no** |
| TrainingEnrollments | Create (direct) | W, no reason | **A**, a required reason | **no** — he nominates |
| TrainingEnrollments | Complete (GET, POST) | M / W, any score | W, by the pass mark | yes |
| TrainingEnrollments | Cancel | W | W | yes |
| TrainingPlans | Create, Edit | W | W (CreatedBy/EditedBy = the session) | yes |
| TrainingPlans | Approve | A, `ApprovedBy = Guid.Empty` | **A**, its approver's id, not by its creator or last editor | **no** |
| MissionFiles | Create, Edit (while proposed) | W | W | yes |
| MissionFiles | Review (new) | — | W | yes |
| MissionFiles | Approve | A, by its creator, one click | **A**, a reviewed mission, a decision, not by its creator or reviewer | **no** |
| MissionFiles | Reject (new) | — | **A**, a reason, final | **no** |
| MissionFiles | MarkOngoing, Complete | W | W | yes |
| TrainingCourses, QualificationCodes, TrainingProviders | Create, Edit | W | W (refused while archived) | yes |
| TrainingCourses, QualificationCodes, TrainingProviders | **Delete → Archive, Restore** | W (hard delete) | W | yes |
| ELearningCourses | Create, Edit, AddModule, AddLesson | W (Edit could publish) | W (no publish field; refused while archived) | yes |
| ELearningCourses | TogglePublish | A | A | **no** (as before by policy) |
| ELearningCourses | **Delete → Archive, Restore** | W (cascaded to enrollments and certificates) | W | yes |
| TrainingCertificates (new) | Index, Details | — | M | yes |
| TrainingCertificates (new) | Revoke | — | **A**, a required reason | **no** |
| Certificates (API) | `api/certificates/verify` | M | M, same route and shape, on the register | yes |
| PublicCertificateVerification (new) | `GET /verify/training/{code}` | — | anonymous (gateway route `training-certificate-verify`) | — |
| EssLearning | Index, Enroll, MyLearning, UpdateProgress, Certificate | ModuleEss | ModuleEss (archived courses not offered; one message per certificate) | — |

## What was built

- **P1 — the approver's role and who acted:** `hr-training-approver` in its five places (roles and `All`, the realm manifest's roles and
  the demo user `e2e-training-approver`, `AcceptanceRoleCatalog`, the module's door, `Iam051`); `HrTraining.Approve` = hr-admin + the
  approver. `TrainingActor` reads the token's subject; every actor field is the session's. The fourteen bound actions take input models
  (`TrainingInputs`; the list is empty, ceiling 0); the e-learning form lost its publish box. `TrainingSeparationOfDuties` holds the three
  rules. `xmin` tokens on nominations, plans, missions, enrollments and certificates. Persona `a-training-approver` (agency A 60; 81 users,
  72 directory entries).
- **P2 — one way into a course:** `TrainingEnrollmentService` (one save: the enrollment with its basis, four checklist rows, the first step
  marked by the actor with the basis's evidence); the nomination's approval and the approver's direct enrollment (with its reason) go through
  it; the partial unique index `IX_TrainingEnrollments_OpenPerEmployeeCourse`; the migration's data step (duplicates cancelled, checklists
  made or marked); the demo seeder by the same rules.
- **P3 — the mission and Payroll:** `Reviewed` (4) and `Rejected` (5) appended; Review → Approve (decision number and day) / Reject (reason);
  `IMissionApproved` + `DecisionNumber`, `DecisionDate`, published once under `DeterministicMessageId`. Payroll: the consumer's inbox, the
  switch `Training:Missions:AllowancesEnabled` (off, in no file), `PayrollAdjustment.SourceReference` unique per agency, the configuration
  page's line. The premium's handler, `PayrollConfiguration` and its fingerprint are untouched.
- **P4 — the certificate:** `TrainingCourse.PassMark` (60 by default), `Failed` (4); `TrainingCertificate` (the register) and
  `TrainingCertificateCodes` (the global index: `Code`, `AgencyId`); `CertificateCode` (16 symbols of Crockford's base 32 from the system's
  generator); `TrainingCertificateService` (the holder's masked name from HR.Core, one message per certificate, one save) for both paths;
  the staff's register pages and the approver's revocation; the staff's API on the register; the data step moving every certificate in under
  a new code; `svc-hr-training` + `hr-core.lookup` in its five places.
- **P5 — the public verification:** `GET /verify/training/{code}` (anonymous, layout-less, no-store, noindex, one 404 answer); the lookup
  reads the index with no agency and enters the row's agency; the gateway's second anonymous route with nothing of the visitor upstream, its
  own per-address limit, the code redacted from logs and audit.
- **P6 — nothing is erased:** Archive/Restore in place of the four Deletes; archived items refused in edits, pick-lists and posts;
  `TrainingRecordGuard` refuses every delete of the service's records; every cascade became Restrict.
- **P7 — the class and the review:** AC-TBH-80a..e (group `training`, second in `prodlike-identity`, limits 66/91) and four server checks;
  the reference check's and the review's findings fixed (see `reports/plan80-progress.md`).

## The stack and the checks before the push

- **Images:** every image built once after the review's fixes — the twelve the fixes do not reach before them, the three they reach
  (hr-training-web, payroll-web, hr-gateway) and the migrator (32 min) after; a Docker Hub drop failed one build, rerun.
- **One prod-like stack** (`RUN_ACCEPTANCE=true`, `ACCEPTANCE_REQUIRE_ALL=true`): the first start failed on RabbitMQ reading its Erlang
  cookie (a first-start race, the file readable a minute later); the second, with no reset, came up (≈20 min, verification Pass: 81 users,
  72 directory entries).
- **AC-TBH-80 once: 5/5** (1 min 10 s). No certificate code in its evidence. Then `down -v`; nothing committed rewritten.
- **Before the push** (on the release branch's HEAD): the Release build `-warnaserror` (0 warnings); the unit suite whole and alone
  **8846/8846** (its first run's test host crashed after 5247 passed, with no failure; the rerun with `--blame-crash` passed whole); the
  architecture project 459/459; the format check; this plan's integration tests and the suites of what it changed with
  `RUN_TESTCONTAINERS=true` (Tbh080, Ops069, CrossTenantRls, Pay054, Gateway, MassTransitConsumerTests, Fun004, Rel004: 94/94); gitleaks,
  actionlint, forbidden, nonprod; the locked restore; the scan for known vulnerabilities; the MassTransit InMemory step (737 passed,
  4 skipped).

## Where this prompt departed from the plan — outcomes

- **The plan file was absent:** the prompt was the specification.
- **One open enrollment per employee and course** (not one «not cancelled»): built; a completed or failed course is taken again (80d).
- **The direct enrollment is the approver's with a reason; a mission's decision is not an enrollment's basis:** built (80a); the second is
  on the deferred list.
- **Every form takes an input model:** built; the binding list is empty (ceiling 0).
- **`ITrainingCompleted` for a pass only, unchanged in shape:** built; its message id is the certificate's deterministic id.
- **The allowance's switch in Payroll, off everywhere; nothing written while off, not even the zero row:** built; proved on PostgreSQL
  (`Tbh080MissionAllowancePostgresTests`) and on the stack (80c: the receipt, no adjustment).
- **The training premium's handler is not touched:** as built.
- **One register for both paths; the old column and table stay, unread:** built.
- **The public page finds a certificate's agency through a global index of codes:** built; no row-level policy added (`Ops069PolicyInventory`
  green), no filter lifted, no public scope entered; the entering is in an Infrastructure class, so no controller joined the named list.
- **The holder's masked name read once from HR.Core:** built; certificates from before have none («غير مسجَّل»).
- **Existing certificates got new random codes; their old numbers do not verify in public:** built (80d's negative; the step's test).
- **The staff's verify API keeps its route and shape:** built; it reads the register by code or by old number.
- **Classroom courses archived too:** built; an archive can be undone.
- **The class in `prodlike-identity` as a group of its own; the same-person rule proved with agency A's administrator:** built (80a..c),
  and by `Tbh080SodTests`.
- **No baseline report:** the counts were read on the demo before the deploy (below).
- **FUN-004's documents and the UAT pack deferred:** on the deferred list. **No evidence committed.**
- **One commit for P4** (the prompt's P4.1 and P4.2 were written together).
- **A sixth migration** (`TBH080_MissionEditor`): the review found that an edit in between defeated the mission's same-person rule.

## Older tests adapted

- `MassTransitConsumerTests.MissionApproved_Creates_PayrollAdjustment`: with the switch off, no row and the receipt recorded.
- `Iam051ModuleFilterAndPoliciesTests`: the approval policy admits the approver and the administrator, and refuses `hr-training`.
- `Fun004HealthTrainingComplianceTests.Certificate_number_and_verify_format` and `MissingModulesRulesTests.Certificate_Number_Is_Deterministic_And_Formatted`:
  the number built from the course, the day and the employee gave way to the random code (its shape, its reading, nothing of the employee).
- The gateway's tests: `GatewayRoutingConfigurationTests` (two anonymous routes, each with its reason; the verify route exact, GET, limited),
  `GatewayUpstreamCookieForwardingTests` (no credential, cookie or agency upstream on it; a staff route still forwards the agency),
  `GatewayRateLimitingTests` (429 after the limit per address, another address left alone, a signed-in visitor not escaping it),
  `GatewayAuditPathRedactionTests` (the code redacted; the default prefixes).
- `MassAssignmentArchitectureTests` (ceiling 14 → 0), `AcPol49VpsChecks` (hr-training-web reads HR.Core's address again),
  `scripts/acceptance-verify.ps1` (81 users, 72 directory entries).

## Defects seen for later plans

- The three `Code` indexes of HR.Training (`TrainingCourses`, `QualificationCodes`, `ELearningCourses`) are unique across agencies.
- Payroll's training premium consumer (`TrainingCompletedConsumer`) has no inbox and no reference.
- `TrainingPlan.PlannedCourses`, `QualificationCode.RequiredCourses` and `TrainingProvider.ContactInfo` are `jsonb` typed as free text on the
  forms: a value that is not JSON fails the save with a 500.
- A nomination's approval appends to its plan's `PlannedCourses` even when the plan is approved.

## For the plans after

- **PLAN-81:** read `main`'s run first; the identity job now carries AC-TBH-80 as the group `training` (limits 66/91).
- **PLAN-82:** —
- **TBH-D:** self-learning (who reaches it, what completes it) and training's handovers to Payroll — the premium's inbox, reference and its
  decision per payment.
- **IAM-H:** scope in HR.Training (its controllers are still «latent»; the two new ones declare their stance).
- **PLAN-83:** the deferred list's PLAN-80 section.
