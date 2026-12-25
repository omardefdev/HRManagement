# PLAN-80 progress

Started (UTC): 2026-12-25T08:46:09Z

## Phases

| Phase | Status |
|---|---|
| P0 — start, preconditions, readings | done |
| P1 — the approver's role and who acted | done |
| P2 — one way into a course | done |
| P3 — the mission, and Payroll | done |
| P4 — the certificate | next |
| P5 — the public verification | pending |
| P6 — nothing is erased | pending |
| P7 — acceptance class, older tests, review, stack | pending |
| P8 — release branch, push, server, merge | pending |

## P0

- Preconditions: no other session running (the six listed sessions are idle, their PRs merged); PR #86's merge is on `origin/main`
  (`63b04fec`); the tree was clean; `ssh hrm-vps whoami` prints `hrm` and the host fingerprint matches; `gh` holds the owner account
  with `repo` and `workflow` (the active one is `omar2def`: push with the owner's token per command).
- The plan file `docs/acceptance-plans/PLAN-80-…` is **absent** (no wave-2A package in the tree): this prompt is the specification (P-1).
  The prompt was written to `docs/acceptance-plans/execution/PLAN-80-AGENT-PROMPT.md` and committed.
- Machine at P0: on battery (58 %), 5.8 GB free → `docker builder prune --filter until=24h` gave 4 GB (9.7 GB free); load ~7.
  Keep-awake: `systemd-inhibit` with the lid included, PID in `artifacts/plan80/keepawake.pid`.
- `main`'s runs: the last finished scheduled `ci` run (51546186687) was cancelled after 48 min, not red on a scenario; a scheduled run
  (51757666089) started at 08:46 — read it before the push.

## Readings (P-3) — what the design rests on

- **HR.Training:** thirteen controllers on `TrainingDbContext`, no service class. Policies `HrTrainingWrite` / `HrTrainingApprove` both
  `hr-admin` + `hr-training` (`RolesPolicy`, from configuration); the door `ModuleHrTraining` is `AddModulePolicy(hr-training)`.
  Fourteen bound actions (the list's ceiling 14 in `MassAssignmentArchitectureTests`). Nominations have no Edit; results have no Create
  action (a `Create.cshtml` view exists, unused). `TrainingEnrollment → TrainingResult` cascades; `ELearningCourse → LearningEnrollment →
  LearningCertificate` cascade; modules and lessons cascade. Unique indexes on `TrainingCourse.Code`, `QualificationCode.Code`,
  `ELearningCourse.Code` (global, not per agency — a defect for later), `LearningCertificate.CertificateNo`, `LearningEnrollment
  (course, employee)`, checklist `(enrollment, step)`.
- **Statuses:** `EnrollmentStatus` Enrolled 0, Attended 1, Completed 2, Cancelled 3 (no path sets Attended today); `MissionStatus`
  Proposed 0, Approved 1, Ongoing 2, Completed 3; nominations use the shared `ApprovalStatus`.
- **Models:** `HealthActor` (the token's subject, `ServerAssignedIdentity.ResolveActorName`); HR.Health's input models with
  `From`/`ApplyTo`; `MedicalWriteOnceGuard.Check(ChangeTracker)` in `SaveChangesAsync`, refusing the delete of any entity of the domain's
  namespace.
- **The role's places:** `HrManagementRoles` (+ `All`), `docker/keycloak/realm-manifest.json` `roles[]` and `demoUsers[]`,
  `AcceptanceRoleCatalog` (in `AcceptancePersonaCatalog.cs`), the door, `Iam051ModuleFilterAndPoliciesTests` rows 130-155.
  Persona: `testdata/acceptance/personas.json` (agency A HQ ordinals in use up to 55 and 62; 56 is free) and `ApprovedRegularPersonas`
  (`AGENCY-A` 59).
- **The call's places:** `deploy/wiring/service-wiring.json` (hr-training: urls, scopes, registrations, calls — model hr-contracts),
  `docker-compose.services.yml` (`ServiceIdentity__Scope`, `Integration__HrCoreBaseUrl`), `docker-compose.local.yml`,
  `deploy/k8s/base/hr-training-web/wiring-patch.yaml`, `Program.cs` (`AddHrCoreLookupClient`), and `AcPol49VpsChecks.Pol49WithoutCoreAddress`
  (hr-training-web leaves it). The lookup client forwards the agency (`ForwardTenantHandler`); `HrCoreLookupItem(Id, Label, Sublabel)`.
- **The careers route:** `careers-public` is the only `AuthorizationPolicy: Anonymous` route (pinned by
  `Upstream_health_routes_are_not_anonymous`). `GatewayAccessTokenTransformProvider` drops `Authorization` and keeps the careers cookie
  on it; every route drops a client's `X-Tenant-ID` and writes back the tenant the gateway resolved (`ForwardResolvedTenant`) — so on the
  verify route that must go too. A path outside `/api/` and `/ui/` is neither audited nor logged by the gateway's "routed" line, and
  `GatewayPathAuthorizationMiddleware` lets it pass. A service stamps `/ui/<module>` as its path base on a path outside it
  (`UseHrConfiguredPathBase`) — harmless for a page with no links. Rate limiting: a global per-user/per-IP limiter; a named policy can be
  set on a route (`RateLimiterPolicy`). Redaction: `PathSegmentRedactor.DefaultPrefixes` (every host) and the gateway's
  `GatewayAudit:RedactedPathSegments` in `appsettings.json`.
- **PLAN-69:** a command on a tenant table with no agency is counted / refused (`Database:Rls:ThrowOnMissingTenant`); a table with no
  `TenantId` is not checked; `TenantContext` takes the token's claim, else `TenantIdFlow` — so an anonymous request that enters the row's
  agency through `TenantIdFlow.Enter` reads under the ordinary policy. Controllers that enter an agency are a named list; a class outside
  `/Controllers/` is not.
- **Payroll:** `MissionApprovedConsumer` has no inbox; `HandleMissionApprovedHandler` (Payroll.Application) writes the allowance when the
  configuration's amount ≠ 0 and always a zero row, marked `Mission-<id>`. Inbox model: `DisciplinaryActionTakenConsumer`
  (`ShouldSkipAsync` / `TryRecordAsync`). Options model: `PayrollActivationOptions`, configured in `Payroll.Infrastructure/DependencyInjection.cs`.
  `AbsenceDeduction.SourceReference` is unique where set (filtered index).
- **`DeterministicMessageId.For<T>(id)`** with `ctx.MessageId = …` on `Publish`.

## Decisions

- (P-1) No plan file: this prompt is the specification.
- (P-4) The same-person rules live in `TrainingSeparationOfDuties` (domain): a nomination's decider ≠ `NominatedBy`; a plan's approver ∉
  {`CreatedBy`, `EditedBy`} — `EditedBy` is a new column set only by the plan's Create and Edit, not `UpdatedBy` (which any later save,
  e.g. a nomination's approval appending to `PlannedCourses`, overwrites, so an edit in between would defeat it); a mission's decider ∉
  {`CreatedBy`, `ReviewedBy`}. An unknown actor never decides.
- (P-4) Actors are shown with `Html.HrUserName(id)` (the gateway's registry fills the name); no name column is stored.
- (P-4) The e-learning course's form loses `IsPublished`: publishing stays the approver's `TogglePublish`, which the organiser's Edit
  could bypass before.
- (P-4) The concurrency token is PostgreSQL's `xmin` (no column); a lost race is answered by `ConcurrencyConflictMiddleware`.
- (P-5) `TrainingEnrollmentService` (Infrastructure) saves the enrollment, its four checklist rows and its first step (evidence
  `nomination:<id>` or `direct:<approver id>`, the approver as `CompletedBy`) with whatever the caller staged, in one save; a unique
  violation of `IX_TrainingEnrollments_OpenPerEmployeeCourse` (`TenantId, CourseId, EmployeeId` where `Status IN (0, 1)`) is the refusal.
  The enrollment keeps `Basis`, `NominationId`, `DirectReason`, `EnrolledBy` (all nullable). Approved (1) and executed (4) nominations
  count as approved for the migration's evidence. The demo seeder cancels a duplicate open row it would make (the count stays 420) and
  marks the first step of every open one with the evidence `seed`.
- (P-6) `MissionStatus` numbers made explicit (0..3 unchanged), `Reviewed` 4 and `Rejected` 5 appended. The decision's day must not be
  after today in Damascus («تاريخ القرار الإداري لا يكون بعد اليوم»). `IMissionApproved` gains `DecisionNumber` and `DecisionDate`
  (`DateOnly?`), set by the publisher with `TenantId`; its message id is `DeterministicMessageId.For<IMissionApproved>(mission)` and its
  correlation id the mission's id. The demo seeder keeps the four statuses of before.
- (P-7) The switch is `MissionAllowanceOptions` (`Training:Missions:AllowancesEnabled`, Payroll.Application, configured in
  Payroll.Infrastructure's DI); the handler writes nothing while it is off. On: one approved system row with `SourceReference`
  `mission-allowance:<id>`, unique per agency (`IX_PayrollAdjustments_Tenant_SourceReference`); the reason names destination and decision.
  `MissionAllowanceAmount` and the fingerprint are untouched. The configuration page shows the switch's state.
- (P-4) Persona `a-training-approver` at agency A HQ ordinal 56; demo user `e2e-training-approver`. Counts: agency A 60, users 81,
  directory 72.

## Open issues

- 2026-12-25 09:32 UTC: battery at 11 % with the charger connected (it had run on battery since P0). Work goes on while it charges; no
  image build or stack below 30 %.

- Disk: 9.7 GB free; P7's image builds need 15 GB (prune again, then this checkout's Release bin/obj).

## Next step


P4: move the drafts in `artifacts/plan80/wip/` (domain: CertificateKind/Status, TrainingCertificate, TrainingCertificateCode,
CertificateCode, TrainingPassMark; infrastructure: TrainingCertificateService, TrainingCertificatePublicLookup; web: the staff's
TrainingCertificatesController and the public controller with their views; `CertificateRegisterStep.sql.txt`) into the tree; then
`EnrollmentStatus.Failed` (4), `TrainingCourse.PassMark`, `Complete` by the mark, the ESS path through the service, the staff API on the
register, the wiring of `hr-core.lookup` (five places), the migration with the step, the seeders, the tests.
