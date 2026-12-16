Started (UTC): 2026-12-16T09:22:07Z

# PLAN-74 progress (checkpoint)

Main folder: /home/omar/HRManagement (the owner's Linux notebook).
Branch: feature/plan-74-mov-promotion from origin/main e383b5c6.

## P0 — timing, keep-awake, preconditions, baseline (in progress)

- Keep-awake: systemd-inhibit PID 1971726 (artifacts/plan74/keepawake.pid).
- Power at start: on battery (ACAD online=0), 72 %. Network: mcr.microsoft.com resolves. Disk: 9.3 GB free of 233 GB (96 %). Load 1.83 on 8 CPUs; RAM 11.7 GB available.
- Preconditions:
  1. No other session running: one idle Claude Code session (PID 16827, resume 0a80c191, cwd this folder, no child process, ~0 % CPU) = PLAN-73's, idle. FIX-WF46J's worktree `.claude/worktrees/ecstatic-goodall-0ed39e` exists (PR #68 open) — not touched; no process in it. Started on `docs/plan-73-merge-note`.
  2. origin/main = e383b5c6 (merge of PR #79). OK.
  3. Working tree clean (only this progress file). OK.
  4. `ssh hrm-vps whoami` = hrm; the host matches the ED25519 fingerprint the prompt names (161.97.185.71). Demo runs 1b56b51a4c4b; its disk 25 GB free.
  5. gh: active account omar2def (cannot push); owner account omardefdev signed in with repo+workflow scopes: use its token per command.
- P-1: merge note cherry-picked (8af75389); the plan file PLAN-74-*.md is nowhere (not on origin/main, no branch, no PR, not in the tree) → this prompt is the specification; prompt written from the session's text and committed (5333e7c6); `docs/plan-73-merge-note` deleted after the check.
- Demo readings (P-3 0.3, read-only, superuser psql over ssh, 2026-12-16 ~09:45Z; raw in artifacts/plan74/demo-*.txt):
  - hr_movements_db: **0 promotions, 0 delegations** (any status), 0 execution records for either → the list for the owner is empty; no open request without a grade code.
  - hr_core_db: agency A only; 500 employees (425 Active, 75 in other states); 425 occupy exactly one position, none two; funded positions all budget year 2026: G1 10 occ., G2 63 occ./5 vac., G4 67/10, G5 95/20, G6 190/40 (no G3 position); no note of a promotion or delegation in any employment record; every open record's regime law50.
  - payroll_db: one active scale GOV-2026 from 2026-01-01, G1 1,200,000 … G10 180,000 (no two grades share a value); 425 active profiles, none without a grade; each employee has ONE version (seeded, no change request → no reliable date); its EffectiveFrom 2015-11..2025-11 (a November each year); 0 MovementPayEffects.
  - Who meets 24 months in grade (law50): by the version's date 391 of 425; by the hire date 425 of 425 (all hired 2005–2024). Since every demo version is a seed version (no change request), D-74-1's fallback (hire date, with the notice) applies to all 425 on the demo.
- Baseline: reports/plan74-baseline.md. Reproduction: Mov074PromotionFlowPostgresTests red on e383b5c6 for the reason (notes line; Payroll 400,000·1·1·0·0 in G-LOW; target vacant; old position occupied; no grade), ~51 s a run; reading + reproduction took ~1 h 05 min (09:30–10:35Z incl. two inventories of 6–8 min each).
- Demo: every vacant position (75) is under a blocking requisition → 0 free positions in any grade.
- Machine: on battery the whole of P0 (72 %); load spikes to 24 come from the owner's restarting hrm-keycloak (java) and my builds; disk 8.6 GB free (below the 12 GB needed for an image build: prune before P6).
Finished (UTC) P0: 2026-12-16T09:46:40Z

## P1 — the grade from its source (P-4): done
- Payroll: `MovementPayPlanner.GradeStandingAsync` + `GET api/internal/movement-pay-preview/grade-standing` (PayrollMovementPreviewS2S, no new scope): the grade in force, the day entered (earliest version of the unbroken run by grade code; placeholders excluded), reliable = applied by a change request, the higher grades by scale value; refusals NoGrade / GradeNotInForce.
- HR.Movements: PromotionRequest gains FromGradeCode/Name, ToGradeCode/Name, the stored estimate, the hold's state (PromotionHoldState), the execution attempt (ExecutionId unique per tenant), rejection/cancel-by members; DelegationRequest gains rejection/cancel-by; PromotionRequestStatus.Rejected=4; DelegationRequestStatus.Rejected=4, Cancelled=5 (added at the end). Migration 20261216095208_MOV074_PromotionGrades (BOM stripped; the snapshot keeps its BOM).
- `PromotionGradeSource` (Infrastructure) + `PromotionGradeRules` (Domain): the create form reads the grade from Payroll (never posted), the target must be one of Payroll's higher grades, the own grade refused with the manual-request text; approval/execution read it again (legacy row / changed / unavailable refuse).
- `ServiceRegimePromotionRules.ValidatePromotion(regime, decisionRef)` replaces the numbers' overload (its test adapted).
- Decision: the scale for «higher» is the one in force on max(effective date, today) (PromotionGradeSource.AsOf): a past date's version starts in the next open month anyway.
- Tests: Mov074GradeMappingTests (13), Mov074GradeRouteHttpTests (real tokens), the plan's unit filters 516/516, architecture 447/447, Mov073PreviewRoute + Msg040MovementsPublishOrder 5/5.
Finished (UTC) P1: 2026-12-16T10:16:54Z

## P2 — the eligibility and the position's hold (P-5, P-6): done
- Eligibility (HR.Movements.Domain/Services/PromotionEligibility.cs): IPromotionEligibilityCheck, PromotionEligibilityService (all outcomes; a regime without rules refuses on its own), TenureInGradeCheck (whole months to the decision's date; a month-end reaches a shorter month's last day; D-74-1 fallback to HR.Core's service start with the notice «محسوب من تاريخ التعيين»), VacancyCheck (only when requires_vacancy), EvaluationCheck (Promotion:RequireEvaluation=false; on → fails by name). Facts: PromotionEligibilityEvaluator/Facts (Infrastructure) — Payroll's standing, HR.Core's service start (added to PLAN-72's answer as ServiceStartDate) and vacancy (new route api/internal/employees/{id}/promotion-vacancy in its own controller PromotionVacancyInternalController under HrCoreMovementEligibilityS2S; no new scope); a silent owner = a failed check with its own text. Creation shows the outcomes (a warning), approval and execution refuse with every reason; the panel shows each check, its measure and its source.
- «Free» in one place: FundedPositionAvailability (Domain) + FreePositions (query, IsFreeAsync, LockAsync = row lock FOR UPDATE, SaveRequisitionAsync = requisition saved under the position's lock refusing a held one). Used by the requisition's Create/Edit (ValidateCreate + save), the picker (held positions not offered), the separation's compensation (reinstatement) and the hold.
- The hold: PromotionPositionHolds (hr_core_db, migration 20261216105109_MOV074_PositionHolds, ENABLE+FORCE RLS via TenantRlsMigrationHelper; UX one per request, UX one Held per position); PromotionPositionHoldService (nearest free in the unit chain by ParentId, then by code, budget year of the decision's date; re-read under lock; unique violation → retried); release (a release before the hold leaves a tombstone so a late hold takes nothing). Contracts IHoldPromotionPosition / IPromotionPositionHeld / IPromotionPositionHoldRefused / IReleasePromotionPosition (Commands/PromotionPositionCommands.cs). HR.Movements: Approve stages the hold through the outbox in the guard's transaction (HoldState Requested); PromotionPositionHeldConsumer (stores the position; a request no longer waiting releases it) and PromotionPositionHoldRefusedConsumer (back to Pending through the guard, the approval's step cleared, the stored estimate cleared); Execute waits for Held when the regime asks for a vacancy. Consumers listed agency-bound; inventory rows added.
- Commit note: P2's two halves share the controller, the finder and the DI file, so they are one commit carrying both subjects.
- Tests: Mov074EligibilityTests (16), Mov074PositionHoldPostgresTests (4, as hr_core_app: nearest/redelivery, two holds of the last position at once, release + release-before-hold, requisition vs hold both ways); unit filters 790/790; Msg040MovementsPublishOrder adapted (a confirmed hold).
Finished (UTC) P2: 2026-12-16T11:13:31Z

## Next step
P3.1 — the saga: PromotionStateMachine (+state table migration MOV074_PromotionSaga), contracts (IStartPromotionSaga, IExecutePromotionParty, IPromotionPartyCompleted/Faulted, resume/cancel/timeout), Execute starts it through the outbox, HR.Movements' consumer of IPromotionExecuted v2 marks executed through the guard (execution record, checklist, ledger), intervention support (SagaTypeNames.Promotion), the replay v2.
