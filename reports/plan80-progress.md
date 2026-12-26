# PLAN-80 progress

Started (UTC): 2026-12-25T08:46:09Z
Resumed (UTC): 2026-12-25T22:58:15Z — the notebook powered off on battery (boot ended 14:01 UTC) after a network drop (EAI_AGAIN) had
stopped the session and both subagents at ~12:35 UTC; back on the charger at 7 %.

Stand-stills:
- 2026-12-25 ~12:35 → 22:58 UTC (~10 h 20 min): a network drop ended the session's turn and the two subagents (reference check, review);
  the machine then ran on battery until it powered off at 14:01 UTC; restarted on the charger at 22:54 UTC.

## Phases

| Phase | Status |
|---|---|
| P0 — start, preconditions, readings | done |
| P1 — the approver's role and who acted | done |
| P2 — one way into a course | done |
| P3 — the mission, and Payroll | done |
| P4 — the certificate | done (one commit for P4.1 and P4.2) |
| P5 — the public verification | done |
| P6 — nothing is erased | done |
| P7 — acceptance class, older tests, review, stack | done — every image built once after the fixes (the twelve the fixes do not reach before them); one stack (second start, RabbitMQ's cookie race on the first); AC-TBH-80 5/5 (1 min 10 s); `down -v` |
| P8 — release branch, push, server, merge | in progress |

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
- (P-8) `TrainingCertificate` (tenant table: code, kind, enrollment, employee, course title and code at the issue, score, masked
  holder, issue time, legacy number, status, revocation) and `TrainingCertificateCodes` (global: `Code` key, `AgencyId`). The code is
  `RandomNumberGenerator.GetString` over Crockford's 32 symbols; a lookup ignores case, spaces and hyphens. `TrainingCertificateService`
  reads the holder's name once (`IHrCoreLookupClient`, label = full name; HR.Core down → nothing saved, «تعذّر قراءة اسم الموظف…»),
  stages the certificate and its index row, publishes `ITrainingCompleted` under `DeterministicMessageId.For<ITrainingCompleted>(certificate)`
  in its shape of today, and saves once with what the caller staged. A failure (below `TrainingPassMark.For(course.PassMark)`, default 60)
  is `Failed` (4): result, completion step, no certificate, no file, no message. The e-learning path issues on its first 100 % only (the
  register decides), so a later 100 % publishes nothing. The staff API keeps route and shape (code or legacy number; `Status` Valid/Revoked).
  The migration's step copies every completed classroom enrollment with a number and every LearningCertificate (old numbers kept, revoked
  kept, no holder name). The seeders no longer write `CertificateNo` or `LearningCertificates`.
- (P-8) `hr-core.lookup` for svc-hr-training in: the wiring matrix (urls, scopes, registrations, calls), `docker-compose.services.yml`,
  `docker-compose.local.yml`, the k8s wiring patch, `Program.cs`; `AcPol49VpsChecks.Pol49WithoutCoreAddress` loses hr-training-web;
  `docs/SERVICE_WIRING_MATRIX.md` re-rendered (`scripts/int037-render-wiring-doc.ps1`).
- (P-9) The public page is `PublicCertificateVerificationController` (`[AllowAnonymous]`, `[OrgScopeNotApplicable]`, one GET) with a
  layout-less view; the lookup (`TrainingCertificatePublicLookup`, Infrastructure) reads the global index with no agency and enters the
  row's agency with `TenantIdFlow.Enter` — no controller enters an agency, so `Ops069SystemBypassArchitectureTests` is unchanged. The
  gateway's route `training-certificate-verify` (`/verify/training/{code}`, GET, `RateLimiterPolicy: public-verify`): the transform sends
  no Authorization, no cookie at all and no `X-Tenant-ID` upstream on it; the policy partitions per client address signed in or not
  (default 20/min, `RateLimiting:PublicVerifyPermitLimitPerMinute`, clamped 1..2000); `/verify/training/` joins `PathSegmentRedactor`'s
  defaults and the gateway's `GatewayAudit:RedactedPathSegments`; the 429 log line goes through the redactor.
- (P-10) `IArchivable` (`ArchivedAt`, `ArchivedBy`, nullable) on the course, the e-learning course, the qualification code and the
  provider; `Archive`/`Restore` (write policy) replace the four `Delete`s; an archived item takes no edit (nor a module, a lesson or a
  publish), is marked «مؤرشف» in its list, is offered in no pick-list (nomination, direct enrollment, course provider, ESS catalogue) and
  is refused in a post (a nomination, an enrollment through the service, a course's provider, a plan's or a code's free list naming a
  newly added archived course). `TrainingRecordGuard` in `SaveChanges`/`SaveChangesAsync` refuses the delete of any entity of
  `HR.Training.Domain.Entities` (the global index included). Every cascade of the service's relations became Restrict (result, modules,
  lessons, learning enrollments, learning certificate); the provider's SetNull stays (no delete reaches it).
- (P-4) Persona `a-training-approver` at agency A HQ ordinal 56; demo user `e2e-training-approver`. Counts: agency A 60, users 81,
  directory 72.

## Open issues

- 2026-12-25 09:32 UTC: battery at 11 % with the charger connected (it had run on battery since P0). Work goes on while it charges; no
  image build or stack below 30 %.

- Disk: 9.7 GB free; P7's image builds need 15 GB (prune again, then this checkout's Release bin/obj).

## P7 — the reference check and the review

- **Reference check** (subagent, read-only): 4 breaks fixed — the public page's Arabic read without `WebUtility.HtmlDecode`; the 404s
  compared with their per-response CSP nonce; a tuple holding an `int[]` in an assertion; a slice past a string's end. Server checks: the
  anonymous request through `NewClient()` (the demo's IP and CA), the switch's `printenv` judged by its exit code. 80c also asserts the
  employee had no adjustment before. Noted: the hire helper's http capture holds its made-up names (as every hiring class).
- **Review** (subagent, read-only), all fixed: (1, high) `CompleteVm.Score` is `decimal?`, `[Required]`, bound invariantly
  (`HrInvariantDecimalModelBinder`) and refused when it did not bind — before, «72.5» in ar-SY bound to 0 and failed the employee; the
  form's default 100 is gone. (2) any failure of HR.Core's lookup (an open circuit included) is the message, not a 500. (3) a mission keeps
  its `EditedBy` (create, edit; migration `TBH080_MissionEditor`) and its decider is neither creator, last editor nor reviewer; a plan from
  before PLAN-80 takes the audit's `UpdatedBy` as its last editor. (4) Payroll's lost race clears the tracker so the receipt is saved.
  (5) the data step also marks an existing unmarked first step (test extended). (6) the public action answers a signed-in caller (a module
  route) the one 404. (7) the create buttons and the e-learning module/lesson forms are shown to the write policy only (and not on an
  archived course).
- Two unit failures of the whole suite (8843/8845) fixed: Payroll's guard that only manual-input commands set an input's approval state or
  origin (the handler now relies on the entity's defaults), and `docs/policy-rules-inventory.csv` (re-generated).
- `main`'s scheduled run 51757666089: green.

## Next step

P8: `release/plan-80` from `origin/main` (unchanged, 63b04fec) with the feature merged `--no-ff`; the final report, the documents, the
deferred list and `reports/plan80-pr.md` committed; the checks before the push (P-12); push; PR; the demo inside CI's wait; merge on green.
