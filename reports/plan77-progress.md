# PLAN-77 progress

Started (UTC): 2026-12-22T17:31:05Z

## Phases

| Phase | Status |
|-------|--------|
| P0 start, preconditions, readings | done |
| P1 one door, in service, one active card | pending |
| P2 every step from the page | pending |
| P3 a hire without a card | pending |
| P4 acceptance class, older tests, stack, review | pending |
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

## Next step

P1.1: HR.Core's `GET api/internal/employees/{id}/status` with its own policy for svc-idcard, the wiring, and IDCard's client.
