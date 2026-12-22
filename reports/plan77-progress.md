# PLAN-77 progress

Started (UTC): 2026-12-22T17:31:05Z

## Phases

| Phase | Status |
|-------|--------|
| P0 start, preconditions, readings | done |
| P1 one door, in service, one active card | done (c87816ed, 1a1f9b4e) |
| P2 every step from the page | done (afdafaad) |
| P3 a hire without a card | done |
| P4 acceptance class, older tests, stack, review | done (8d5a5ea7, f18cc4c6, cb6691d5) |
| P5 release, push, demo, merge | pending |

## P0 (2026-12-22)

- Preconditions: no other session running (list_sessions: all idle); main folder; origin/main = 95e10993 with PR #83's merge;
  tree clean; ssh hrm-vps answers `hrm` and the known host key matches the fingerprint the prompt names; gh holds the owner
  account (repo, workflow) beside the active `omar2def`. Power on AC (100 %), 20 GB free, load 1.5, 11.8 GB RAM available.
- The plan file `docs/acceptance-plans/PLAN-77-ida-card-journey.md` is absent (neither on origin/main nor in the tree):
  this prompt is the specification (P-1). The prompt was written to `docs/acceptance-plans/execution/PLAN-77-AGENT-PROMPT.md`.
- main's last runs: the merge push run is a dedupe (green); the scheduled `ci` of 08:38 failed on the YamlDotNet advisory
  (Security scan, CodeQL build) that PR #83 fixed — no red scenario, no fix PR needed.

## Readings (P-3)

- `CardRequests/ProcessRequest`: GUID serial, no expiry, first design when none sent, no message, one save (Wf046HrCoreSideTests
  pins «one save»). `IssuedCards/Create`: status/dates from the form, code-service serial, `Publish<ICardIssued>` then one save
  (bus outbox, IPublishEndpoint scoped; OutboxPublishArchitectureTests allows IPublishEndpoint in IssuedCardsController only).
- Guards: `Wf046CardIssuanceArchitectureTests` (two issuing sites, one `Publish<ICardIssued>` site, Renew issues nothing);
  PLAN-40's R1/R2 (publish then one save, or `OutboxUnitOfWork.ExecuteAsync` / explicit transaction for intermediate saves).
- Separation party (`PartyAckConsumers.cs`): execution revokes Active and Lost cards with markers; compensation restores exactly
  the marked ones. The index can live with both: execution only revokes; compensation must check «no other active card» (P-5).
- **Finding that shapes P-6:** a recruitment hire creates its employee as `PendingActivation`
  (`RecruitmentHireClosureService`), and he becomes Active only after the hire completes (`HireCaseCompletedDiwanConsumer`), which
  needs `IdentityIssued`, which needs the card. So «in service» for a card must admit `PendingActivation` (an employee being
  appointed), or every recruitment hire deadlocks and AC-IDA-77a cannot pass. The prompt's exclusions (suspended, separated, dead,
  merged, anonymised) do not name it; recorded as a deviation and as a rule for the owner to confirm.
- S2S: HR.Core's internal routes each have a policy in `ServiceAuthorizationExtensions.cs` (model: PLAN-72's
  `EmployeeMovementEligibilityInternalController` + `HrCoreMovementEligibilityS2S`); the client model is HR.Movements'
  `HrCoreMovementEligibilityClient` (`AddServiceAuthenticatedClient`, 5 s, any failure refuses). The realm is rendered from
  `deploy/wiring/service-wiring.json`; svc-idcard's scope string is also in `docker-compose.services.yml`,
  `deploy/k8s/base/idcard-web/wiring-patch.yaml` and `Iam051DirectServiceWriteTests`.
- Hire: `HireWizardController.CompleteMedicalStep` + `CompleteHireChecklistStepCommand` is the model; the gateway names the
  wizard's posts in `GatewayPathAuthorizationMiddleware` (Step3Approve → HrManagementApprove = admin or hr-management-approver;
  acc-a-contracts-maker holds hr-contracts only). `HireCaseSupport.MarkIdentityIssuedAsync` has no caller.
- Acceptance: `CrossServiceJourney.CardDraftAsync` invents an employee id; AC-INT-37c inserts an approved request by SQL and posts
  `IssuedCards/Create`; `AcceptanceLeaverFixture.HistoryAsync` posts MarkLost with no form; the hire helper
  `HireThroughTheSagaAsync` has `afterHire` and completes the checklist by SQL in `CompleteThroughTheSagaAsync`.
- IDCard's default route is `CardRequests/Index`; `Home/Index` is a static welcome page today.

## P1 (2026-12-22)

- P1.1: HR.Core `GET api/internal/employees/{id}/status` (`EmployeeStatusInternalController`, policy `HrCoreEmployeeStatusS2S`: svc-idcard
  alone, hr-core.lookup); svc-idcard gains hr-core.lookup and the one call (matrix, rendered doc, compose, k8s, Iam051's table, the
  wiring guard's allow-listed policies). IDCard's `HrCoreEmployeeStatusClient` fails closed (5 s; 404 → not in service).
- P1.2: `CardIssuanceService.IssueFromRequestAsync` is the one place a card is made (OutboxUnitOfWork: the replaced card saved first,
  then the card, the request Processed, the checklist's Designed/Issued, `ICardIssued` with a deterministic id). `IssuedCards/Create`,
  its view and the form's members are gone; `ProcessRequest` takes the design chosen on the request's page (no default). The automatic
  draft gets its checklist; a request is refused at submission while the employee holds an active card. Migration
  `IDA077_CardUniqueness` (data step constant, FORCE lifted and restored on IssuedCards and CardDesigns; newest active card by IssuedAt
  then Id stays; expiry = Damascus day + ValidityDays or 60 months) then the partial unique index `UX_IssuedCards_OneActivePerEmployee`
  and `UX_IssuedCards_Serial`. The migration also adds P2's columns (revocation reason/code/by, loss, urgent report, proxy delivery), so
  there is one migration. Compensation: a card goes back to active only while no other active card exists.
- Decision: «in service» admits PendingActivation (see the readings); SerialNumber's column type is left as it is (text) to avoid
  rewriting the demo's column; `SignatureOrReceipt` stays text (an existing column) and the new texts have their lengths.

## P2 (2026-12-22)

- `CardLifecycleService`: print, delivery (holder or proxy with name and authority; receipt text or file), loss with reason, revocation
  with reason (`ICardRevoked`, code only, deterministic id), urgent report (4 h stored on the card) then urgent revocation (one click
  records both and needs the reason), expiry button and `ExpireDueAsync`; `RequestReplacementAsync` (state, open request, active
  substitute, in service). Each marks its checklist step. `CardExpiryJob` (per agency, advisory lock 4_001_020, interval 1440, first pass
  after 60 s) joined ops069-hosted-services.json and restore-drill-isolation.json. `ICardRevoked` joined the publisher inventory, the
  schema inventory (ICardIssued too), the mesh audit. Home/Index lists open urgent reports and marks «تجاوز المهلة»; the nav links it.
  The card page shows each button in its state only; a request's cancellation needs its reason and shows «ملغى» with reason and time.
- Policy catalog: IDCard.Lifecycle's call site moved to CardIssuanceService.cs (docs/POLICY_DOMAIN_REGISTRY.md rewritten by its test's
  switch); three new *Rules.cs files joined docs/policy-rules-inventory.csv.
- Tests: Ida077IssuanceServiceTests, Ida077RenewRulesTests, Ida077CardStepsTests (unit, 61), Ida077CardUniquenessPostgresTests (8, as
  the app role under FORCE with the real bus outbox) green; Ops038's two card tests moved onto the service; the P2 guard set (1351) green.

## P3 (2026-12-22)

- `HireWizardController.CompleteIdentityStep` (HrManagementApprove; evidence and reason required; open item, hire neither cancelled,
  rejected nor archived; records CompletedBy/Name) through `CompleteHireChecklistStepCommand`; the rule is
  `HireWorkflowRules.IdentityManualCompletionRefusal` (unit-tested). The gateway names the post beside Step3Approve with the same policy.
  Step2 shows the form to admin / hr-management-approver while the item is open. `HireCaseSupport.MarkIdentityIssuedAsync` (no caller)
  removed. `CardIssuedHireChecklistConsumer` now cites the card's serial as the item's evidence; it still leaves a completed item alone.

## P4 (2026-12-22, in progress)

- Older acceptance code adapted (CardDraftAsync hires by HR.Core's form; design chosen at every processing; AC-WF-46c; AC-INT-37c;
  the leaver fixture's loss through its form; the two demo checks issue for a real employee as a replacement). AcIda77CardJourneyTests
  a–f, fixture AC-IDA-77-report-aged (+ runner script, index with hash, README, AC-V1T-68d's list), ci-scope (prodLike main), ac-ownership,
  ci.yml prodlike limits +15 (150/125), AcIda77VpsChecks (4 read-only). Committed 8d5a5ea7.
- Reference check (read-only subagent): no definite failure; two doubtful points fixed (the demo checks pick a design of the demo's agency;
  77f cancels the requests it leaves).
- Images: hr-contracts 238 s, hr-core 308 s, gateway 78 s, idcard 81 s (the gateway's rebuild removed the old image that carried the
  runtime base tag; re-tagged from the new gateway image). The migrator is not yet rebuilt.
- Demo inventory read early (read-only, `artifacts/plan77/inventory-before.txt`): running tag e4dd032ea215 (on origin/main); 36 duplicate
  active cards of 2 employees to be revoked by the rule (002261f6… 35 active → keeps 3ff68086…; 01b28b6e… 3 → keeps 61c8751f…); 30 cards
  without expiry; **no repeated serial**; 5 hires with the identity item open; 25 GB free.
- **Stand-still from 19:13 UTC: on battery at 30 %** (unplugged since about 18:50, 63 % then): no image build and no stack start until
  the charger is back (the rule of the prompt). **Resumed 19:27 UTC** on AC (battery 17 %): 14 min stood still. The network also dropped
  about 19:20 (EAI_AGAIN): the independent review's run stopped and was resumed.

- Independent review (subagent, given the prompt and the diff): one serious defect — **IssuedCard had no concurrency token**, so two
  steps on one card at once (two revocations, a revocation and the expiry job, a replacement and a revocation, the separation party and a
  revocation) could overwrite each other and stage a second `ICardRevoked`. Fixed: xmin on IssuedCard (the migration regenerated
  before the migrator was built), every lifecycle step refuses a changed card by its text, the expiry pass waits for its next run; a
  PostgreSQL test of two revocations at once. Smaller: an urgent report stays open only while its card can be revoked; the replacement
  button shows only when accepted; Edit only on an active card; a second open replacement is not submitted; a request processed twice
  at once gets its own text; a comment. Committed cb6691d5. Left as doubtful (reported): an Admin who made a hire can complete its
  identity item (the policy decides, as the prompt says); a lost card stays lost when its employee gets a new (non-replacement) card.
- Images after the fixes: idcard 180 s; the migrator 3,428 s (NuGet timeouts, a load of 13-15). Stack + classes started 20:41:53 UTC:
  the acceptance job on the prod-like profile with the images built here, the stages main, isolated, s2s42, identity and compensation,
  and this plan's class with the six older classes it adapted (log `artifacts/plan77/stack-run.log`). AC-INT-37b needs the Playwright journey, which does not run here: expected blocked.

- First stack start (20:41) failed: RabbitMQ unhealthy at a load of 10-13 (a known flap here); reset, waited for a load under 4, restarted
  20:55. **Stack + classes: `acceptance-job: PASS`** (stack 1250 s): prodLike-main 12/12 (AC-IDA-77a–f, AC-POL-49) 283 s;
  AC-INT-37 8/8 159 s; AC-WF-46 9/9 193 s; identity (AC-SEP-62) 8/8 676 s; compensation (AC-SEP-63) 8/8 448 s; s2s42 (AC-WF-46j) 1/1
  49 s. AC-IDA-77's evidence (local, not committed): 77a serial ID-2026-0000003 with its CodeIssuances row, 1825 days, one ICardIssued,
  the hire's item `card:ID-2026-0000003`. The job took its stack down.

## P5

## Next step

When on AC: build the migrator (remove plan77-hold-migrate and the old hr-migrate:local first), then the prod-like stack with
AcIda77CardJourneyTests and the adapted classes (AcWf46CrossServiceApprovalTests, AcWf46PolicyOrphanTests, AcPol49EngineScopeTests
(policy stage), AcInt37ProductionWiringTests, AcSep62/63 via the leaver fixture); apply the independent review's fixes.
