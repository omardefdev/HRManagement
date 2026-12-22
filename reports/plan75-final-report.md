# PLAN-75 — final report: a governed disciplinary decision (ER-A)

The plan file `docs/acceptance-plans/PLAN-75-er-governed-disciplinary-decision.md` was not in the repository (not on `origin/main`, not
in the tree): the prompt (`docs/acceptance-plans/execution/PLAN-75-AGENT-PROMPT.md`) was the specification. Built in the build-phase form
(owner, 2026-12-17); GitHub's CI on the PR is the gate. What happened after the push (the PR's run, the demo, the merge) is in the
session's reply and `artifacts/plan75/after-push.md`, not here.

## For the owner

**What changes for the people who use it.** A disciplinary penalty can no longer be issued on its own. Compliance first opens an
inquiry and assigns an investigator (an employee, never the person concerned); the investigator alone closes it, with the record of the
hearing or of the written waiver (a file uploaded to File.Storage) and a conclusion. Only then can a decision be made, on that inquiry,
for that employee — one decision per inquiry. A warning is approved by compliance then the administrative approver; a suspension (and a
penalty with no name of its own) also needs the final disciplinary authority; a dismissal adds a legal review before the last two
steps. Approval no longer reaches payroll or HR.Contracts: compliance records the notification (acknowledged, or refused before two
witnesses, with its document), which starts a 15-day appeal window; the day after it ends, the decision becomes final and only then is
its effect sent. An appeal recorded inside the window is decided by an authority who took no part in the decision.

**The rules as built, for you to confirm:**
1. The **expedited execution** is asked for by the decision's maker, with a mandatory reason that every approver sees, and is approved
   with the decision itself (the chain's last step); an approved expedited decision sends its effect at the approval, and its
   notification and appeal go on as for any decision.
2. An **appeal is recorded by a compliance user for the employee** (his own channel is ER-E, wave 3) and **decided by a holder of
   `er-decision-authority` who took no part** — not the creator, the issuer, the submitter, the inquiry's investigator, or any approver of
   the request.
3. **«Modified» only to a lighter type** (warning < suspension < dismissal); a warning and «other» can be upheld or revoked, not modified.
4. **«Other» takes the suspension's chain** (it ends at the final authority).
5. **A dismissal's four steps:** compliance, legal review (`hr-admin` until a legal officer's role exists), the administrative approver,
   the final authority — four different people.
6. The window is **15 days from the notification**, stored on the decision, shown as «مؤقتة حتى اعتماد الكتالوج القانوني» until the legal
   catalogue's value is approved (D-ER-1).

**Two things only you can arrange:** whoever records a hearing or a notification must be able to upload to File.Storage (its upload
rule is unchanged: `hr-admin` or `file-storage`), and **the two roles `er-investigator` and `er-decision-authority` must be given to
people in every agency** (an investigator's account needs his `employee_id`). A request whose step has no holder waits in the inbox.

**Decisions approved before this plan** stay as they are: no state («قرار سابق لقاعدة التبليغ»), never republished or reopened, never
read by the finality job. An appeal already pending on one of them is decided through the new page (recorded first) — the only change
such a decision can take. The demo's list is in the session's reply.

## What was built

- **P1 (roles, inquiry).** `er-investigator`, `er-decision-authority` in the realm manifest (two demo users), constants, the persona
  catalog (`acc-a-er-investigator`, `acc-a-er-authority`), four policies (`Compliance.InquiryAccess/InquiryClose/AppealAccess/AppealDecide`)
  and their named gateway paths (`GatewayComplianceErPaths`); `Module.Compliance` is not widened. `DisciplinaryInquiry`
  (`ER075_Inquiry`, forced RLS), `DisciplinaryInquiriesController` (class override, writes with their own policies, central-only stance),
  the decision's link (unique index), the investigator among the excluded approvers and in the outcome guard, the inquiry's facts.
- **P2 (chain by penalty).** `DISCIPLINARY-APPROVAL-MAJOR` and `-DISMISSAL` seeded as PLAN-60's second code; PLAN-43's guardrail table
  gains a per-code last step (`LastStepRoleByCode`) with per-code floors and required roles, so a workflow administrator cannot publish a
  chain that drops the authority or the legal review; the code stored on the decision (`ER075_ChainByPenalty`).
- **P3 (cycle).** `DecisionState` (none, awaiting notification, notified, appealed, final, annulled; `ER075_DecisionCycle`); `Notify`;
  `DisciplinaryFinalityJob` (per agency, advisory lock, injected `TimeProvider`, Damascus day); the effect at finality only, once;
  the expedited execution.
- **P4 (appeal).** `DisciplinaryAppeal` (`ER075_Appeal`, forced RLS), `Appeal` on the decision's page, `DisciplinaryAppealsController`
  (`Decide` replaces `DecideAppeal`), the three outcomes and what each publishes, `IDisciplinaryAppealDecided`.
- **P5 (input models).** `DisciplinaryActionInput`, `ComplaintInput`; Compliance's entity-binding list 11 → 8.
- **P6.** AC-ER-75a..f (`AcEr75DisciplinaryDecisionTests`, prodLike main, required), the indexed fixture `AC-ER-75-notification-aged`
  and its script, `AcEr75VpsChecks.cs` (four read-only checks); unit tests `Er075InquiryRulesTests`, `Er075DefinitionSelectionTests`,
  `Er075DecisionStateTests`, `Er075AppealRulesTests`; `Er075FinalityPostgresTests` on PostgreSQL as the app role (5 tests).

## Where the prompt departed from the plan's text — outcomes

- The plan file was absent → the prompt was the specification (above).
- «Executed» is not a state → built so: `OutcomePublishedAt` says when the effect left.
- The expedited execution asked by the maker and approved with the decision → built (rule 1).
- Time in the acceptance class by an indexed fixture → built (`AC-ER-75-notification-aged`), the window's arithmetic proved with an
  injected clock on PostgreSQL; no clock or switch in the product.
- The appeal recorded by compliance, decided by a non-participant authority → built (rule 2).
- An appeal never heavier → built (rule 3). «Other» on the suspension's chain → built (rule 4). The dismissal's legal review before the
  last two steps → built (rule 5).
- The new definitions seeded as PLAN-60's second chain → built; the guardrail table needed a per-code last-step role (an addition beside
  PLAN-60's per-code required roles, not a design change).
- The architecture test's list for Compliance → 8 rows.
- The two roles reach named pages only → built (class-level overrides; each write names its own policy; `ModuleOverridesAreDeclaredTests`
  unchanged).
- Documents are File.Storage files attached by id → built; who uploads is unchanged.
- «Refuse a submission when nobody holds the authority» → not built (no service knows who holds a role).
- Two demo users → added in the manifest; on the demo by `add-demo-user.sh` (see the reply).
- No evidence committed → none committed.
- Found while building: `ServerAssignedIdentity.ResolveActorEmployeeId` returns the user id (`sub`), not an employee; the investigator's
  close uses the `employee_id` claim (`HrOrgScopeVisibility.GetEmployeeId`).

## Proof before the push (local)

- One prod-like stack (the applications on their roles under forced RLS), this plan's classes only: AC-ER-75a..f and AC-SEP-61a..h
  14/14 (14 m 41 s), AC-WF-46a..i 9/9, the acceptance guard PASS. The stack's verification needed the two persona counts moved
  (`DATA-AUTH` 75, `DATA-DIRECTORY` 66). The stack was stopped once and restarted: the notebook ran on battery (51 % → 30 %).
- PostgreSQL as the app role (`RUN_TESTCONTAINERS`): `Er075FinalityPostgresTests` 6/6 (the window's last day and the day after on an
  injected clock, two passes and one effect, two due decisions in one pass, an appeal left to its authority, an expedited decision
  published once, a modified one with its lighter type, one decision per inquiry), with Wf046, Wf043 and Sep061's suites.
- A read-only reference check of the acceptance code against the source (no mismatch; two vacuous assertions fixed) and one independent
  review of the diff (no defect of the «Never» list; a stale-instance approval after an edit, participants over earlier rounds, the
  decider's employee, undefined enum values, the subject's and investigator's existence, unique-index races and the modified type on the
  page fixed, each with a test where a rule is concerned; the dismissal's step order is already raised back by the start-up check).

## Older tests adapted (meaning kept)

AC-WF-46d..g: each warning rests on a closed inquiry; 46d now ends at «approved, awaiting notification» with no payroll record after
60 s (the effect once is AC-ER-75c's); 46g's edit page names the inquiry, not the employee. AC-SEP-61e: the dismissal takes
`DISCIPLINARY-APPROVAL-DISMISSAL` (four approvers, `a-directory-checker` for the legal review) with an expedited execution and its reason,
so the separation draft opens as before. `AcWf46VpsChecks.cs`: the warning check now proves a decision without a closed inquiry is
refused and writes nothing (declared AuditOnly). PLAN-46's unit and PostgreSQL tests: publishing at the approval kept through an expedited
decision; a plain approval publishes nothing. Phase-4's flag tests replaced by the new rules; the definitions' pins (`Wf043`, `AcWf43VpsChecks`,
`Wf043GovernanceIntegrationTests`), the audience pins (`Wf045`, `Wf046HrCoreSideTests`), `SensitiveActionsHaveApprovalPolicyTests`
(`DisciplinaryAppeals.Decide`), the hosted-services list, the policy-rules inventory, the publisher inventory, the event schema inventory.

## Defects seen for later plans

- `ServerAssignedIdentity.ResolveActorEmployeeId` is misnamed (it returns the user id); `IssuedBy` on disciplinary actions has always held
  a user id. Worth renaming in IAM's wave.
- The dismissal's legal review is held by `hr-admin` (any administrator of the agency) until a legal officer's role (D-ER-5) exists.

## For PLAN-76

1. States: `DecisionState` 0 none (before the rule), 1 awaiting notification, 2 notified (deadline stored), 3 appealed, 4 final,
   5 annulled; `EffectiveActionType` holds a modified decision's lighter type.
2. `IDisciplinaryActionTaken` (message id from the action) leaves once: at finality (the job, or an appeal upheld/modified — with the
   lighter type), or at the approval of an expedited execution; never for an annulled decision.
3. `IDisciplinaryAppealDecided` (message id from the appeal) leaves with every appeal decision: `Outcome` (Upheld, Modified, Revoked),
   `ActionType`, `SubstituteActionType`, `EffectPublished`.
4. To compensate: `EffectPublished = true` with `Modified` (reduce to the lighter type) or `Revoked` (reverse) — an expedited decision
   or one from before PLAN-75; the page says «تُعكس آثاره يدوياً» until then.
5. The hook for «a penalty in force blocks a promotion» (`IPromotionEligibilityCheck`) can read final decisions (state 4) and their
   effective type.
