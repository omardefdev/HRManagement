# PLAN-78 — final report: the medical decision and its effect on employment (TBH-A)

The plan file `docs/acceptance-plans/PLAN-78-tbh-medical-decision-governance.md` was not in the repository (nor the wave-2A package):
the prompt (`docs/acceptance-plans/execution/PLAN-78-AGENT-PROMPT.md`) was the specification. Built in the build-phase form; the gate is
the PR's CI run. AC-TBH-78's evidence of record is the folder `AC-TBH-78` in the artifact of the PR's last green run (nothing under
`acceptance-evidence/` is committed).

## For the owner

**What changes, for whom.**

- **A clinician** records a consent on the medical record's page — its purpose, its last day (a year by default, ten at most) and the
  signed document the file store accepts for it — and withdraws an active one with a reason. The record's edit no longer touches consent
  (nor moves the record to another employee). With no active consent he issues nothing, except an urgent «لياقة للعمل» recommendation by
  the emergency override with a written reason, which another clinician reviews from «التجاوزات الطارئة» within 72 hours.
- **The committee**: the occupational-health director forms it; clinicians ask to join from its page; he confirms each with his days and
  names a chair. A member of a committee that can sit proposes a report (from the record's page); each member records his own presence and
  vote; the maker or the chair closes the session at the quorum; the director approves or rejects it. Only then does it have an effect, and
  it changes afterwards only by a revision decision of the committee.
- **HR's movements office** finds «التكليفات الطبية»: a request for limited duties or desk work that an approved decision opened; it accepts
  it or refuses it with a reason. Accepting writes nothing in the employee's record.
- **Payroll** finds «التعويضات الطبية»: a request with the committee's explicit amount and legal reference; Payroll's approver approves it
  (one approved adjustment, paid by the first regular run that covers the employee) or rejects it. A single doctor's recommendation moves
  no money any more.

**The rules as built, for your word** (each can be changed by a later plan; none is a legal value):

1. A member is a clinician who asked to join and whom the director confirmed; the administrator is neither a clinician nor the director
   (outside demo mode he is out of the committees' pages, as he is out of the clinical ones).
2. The quorum: more than half of the committee's sitting members, never fewer than three, the chair present; a decision needs more than
   half of those present for it. A tie fails.
3. The director approves; he is neither the report's maker nor one who attended its session.
4. The override is for «لياقة للعمل» alone, reviewed within 72 hours by another clinician; an objection is recorded and shown and withdraws
   nothing by itself.
5. A consent always has its document; several may be active at once; the carried-over ones (no document) stay valid until they end or are
   withdrawn.
6. A revision is taken by a committee that can sit on that day (not necessarily the original one), and needs no new consent.
7. The assignment is accepted by the movements office under HR.Movements' own approval policy, outside the five movement types' gate and
   chains, and writes nothing in the employee's record.
8. The committee writes a compensation's amount and legal reference; Payroll's approver approves it; the first regular run pays it.
9. A committee's «عودة للعمل» changes no status (D-TBH-1); there is no «إنهاء» type (a committee's retirement opens the Medical separation).
10. `MedicalCompensationDefaultAmount` stays in the certified pay framework and its fingerprint, unread.

## What was built

- **P1 — consent and override.** `MedicalConsent` (row security, a concurrency token, written once: `HealthDbContext` refuses any change but
  the one withdrawal, and every delete); migration `TBH078_Consents` with its data step (lifts forced row security, carries each old
  consent of the old rule's shape once, invents none; the four old columns stay in the database); the record's page with its two forms;
  `MedicalRecordInput`; «حذف» became the cancellation; the seeders write consents as rows. `svc-hr-health` gained `file-storage.references`
  and one call (wiring manifest, compose, k8s patch, rendered matrix). `EmergencyOverride` (one per recommendation, its review written
  once), `EmergencyOverrides/Index`, the recommendation's input models (its edit corrects the details only).
- **P2 — the director and the committee.** The role `hr-health-director` (realm manifest with four demo users, `HrManagementRoles`, the
  acceptance catalogs and three personas), `HrHealth.Director` (that role alone) and `HrHealth.CommitteeAccess` (the clinical roles and the
  director, hr-admin excluded outside demo mode); the director joins `Module.HrHealth`; the module's root sends a non-clinician to the
  dashboard. `MedicalCommittee`, `MedicalCommitteeMember`, `MedicalCommitteeAttendance`; the report's status, decision fields, revision
  fields and token; «عمل مكتبي» and «تعويض» appended; `MedicalCommitteeDecisionService` stages `IMedicalDecisionIssued` (grown by
  `DecisionId`, `ReviewDate`, `CompensationAmount`, `LegalReference`; `Notes` empty) in the approval's save; migration `TBH078_Committee`
  marks every older report «صدر قبل حوكمة اللجنة».
- **P3 — the effects and the revision.** HR.Core's medical consumers write one history row (an Arabic line per code), no status, no
  employment record. HR.Movements: `MedicalDutyAdjustmentRequest`, its consumer and pages. Payroll: `MedicalCompensationRequest`, its
  consumer (receipt staged with the row), pages and approval; the single recommendation's consumer, command, handler and
  `MedicalCompensationRules` removed. The revision: `IMedicalDecisionRevised` (new contract) and its consumers in HR.Contracts (Draft
  cancelled or flagged), HR.Movements and Payroll (cancelled, marked «يحتاج قراراً», adjustment rejected through a second setter in
  `ManualInputApproval`, a placeholder when the revision comes first) and HR.Core (one history row).
- **P4 — the proofs.** AC-TBH-78a..f (`AcTbh78MedicalDecisionTests`, prodLike main) with the shared helper
  `AcceptanceMedicalCommitteeJourney.cs`, the indexed fixture `AC-TBH-78-override-aged` and its script, the payroll window 2033-01..06;
  AC-SEP-61f through the committee; `AcTbh78VpsChecks.cs` (four read-only checks); unit tests `Tbh078ConsentTests`, `Tbh078QuorumTests`,
  `Tbh078OverrideTests`, `Tbh078RevisionContractsTests`; PostgreSQL tests `Tbh078DecisionEffectsTests` (5/5 as the app roles under
  forced row security). **On the local production-like stack: AC-TBH-78a..f and AC-SEP-61a..h, 14/14 in 421 s.** The stack needed every
  service image rebuilt (the persona file is embedded in each) and the two persona counts of `scripts/acceptance-verify.ps1`.
- **The reference check** (a read-only subagent, before the stack) found the compensation amount's binding under ar-SY; **the independent
  review** found the edit after a vote, the audit log's clinical text, a log line, two committed test outputs and small refusals. All fixed.

## Where this prompt departed from the plan's text — outcomes

| Departure (the prompt's list) | Outcome |
|---|---|
| The plan file absent; the prompt is the specification | It was absent (and no wave-2A package in the tree); built from the prompt. |
| The four old consent columns leave the model, not the database | Done: `TBH078_Consents` drops nothing; the columns are unread and unwritten; dropping them is on the deferred list. |
| The override for one type, in one place | Done: `MedicalRecommendations/Create`, «لياقة للعمل» only; the committee's `Create` lost the parameter. |
| Members ask to join; the director confirms | Done: `RequestToJoin` checks the clinical role itself; `Confirm`, `SetChair`, `RemoveMember` are the director's. |
| The quorum is a rule, not a setting | Done: `MedicalCommitteeDecisionRules.EvaluateQuorum` (max(3, half + 1) of the sitting members, the chair present, a strict majority). |
| The approver neither the maker nor one who attended | Done (`CheckDecider`), for the rejection too. |
| No «إنهاء» type; «عمل مكتبي» and «تعويض» appended | Done; the stored numbers kept (a test pins 0..5). |
| Older reports marked as from before, no approver invented | Done: `TBH078_Committee`'s data step; the seeders write theirs the same way, still drawing among the four old types. |
| A committee's «عودة للعمل» sets no status | Done: HR.Core's consumers set no status for any code. |
| The assignment accepted by the movements office | Done: `MedicalDutyAdjustments` under `HrMovementsApprove`, outside the five types' gate, checklists, sagas and the approver's paths. |
| `MedicalCompensationDefaultAmount` not deleted | Done: stored and hashed, read by nothing; the form says «لم يعد مستعملاً». `Pay054HashV2Tests` and `Pay054FrameworkHttpTests` untouched. |
| Payroll's consumer of a single recommendation goes, its queue removed on the demo | Done in code; the demo's queue: see the after-push notes. |
| No `MedicalDecisionRevision` table; a revision by a committee that can sit, with no new consent | Done: `RevisesReportId` on the report; one open revision per original (a partial unique index). |
| A revision reverses nothing carried out | Done: an accepted request is marked «يحتاج قراراً»; an adjustment a run holds is untouched; a separation that moved on is flagged. |
| «The maker approves → refused» by the policy in the browser, the rule by unit test | Done: AC-TBH-78c (403 for the maker) and `Tbh078QuorumTests`. |
| Time passes by one indexed fixture | Done: `AC-TBH-78-override-aged` (73 hours). |
| The data inventory on the demo before its deploy | See the after-push notes. |
| FUN-004's documents, the UAT pack and the DPIA's text deferred | Listed in `reports/wave2a-deferred.md`. |
| No evidence committed | None committed. |

**Further departures, recorded as they happened:**

- **The file store's reference policy names its callers** (`ServicePolicies.FileStorageReferences`): adding the one call meant adding
  `svc-hr-health` to that list, as hr-training's call was added; the file store's image was rebuilt for it. No other file-store policy
  changed.
- **`HrHealth.CommitteeAccess` is in `Authorization:AdminExcludedPolicies`** (Production, Staging and the prod-like compose), so the
  administrator's exclusion from the clinical policy holds for the committee pages too.
- **The module's root** stays the recommendations' list for whoever passes the clinical policy (the policy is checked in the action, so
  the root answers 200 as the smoke expects); anyone else of the module — the director, the non-clinical role — is sent to the dashboard.
  A first version redirected every user from `Home/Index`; the demo's smoke (module UIs answer 200) caught it after the push.
- **AC-PAY-55c's precondition no longer counts a rejected adjustment** (PR #85's first full run): it asked agency A for no adjustment
  outside a run with an amount, rejected ones included, while its own text and the run's inputs take approved ones only. AC-TBH-78e
  leaves one — its compensation, rejected by the committee's revision after the calculation that read it was cancelled — and 55c, run
  after it, stopped (55d and 55e with it). The query now leaves out `Rejected`; nothing else of the class changed.
- **prodlike-final's limits follow prodlike's** (`ci.yml`, 77/102 → 150/175): it waits for prodlike's folders, and prodlike's stage now
  takes about 85 minutes, so its old 77 cut it on PR #85's run before prodlike had finished. The prodlike job's own limits were raised
  by 20 (QA-066) earlier in this plan.
- **A report is proposed from the medical record's page**, so the employee is shown by name; the form offers the committees the clinician
  sits on today that can sit.
- **Consents, overrides and attendance rows are write-once by a guard** in `HealthDbContext` (no change but the withdrawal or the
  review, no delete), beyond the prompt's wording.
- **A draft is not edited once a member voted** (the independent review): the votes would count for another recommendation.
- **A compensation's amount binds invariantly** (the reference check): HR.Health's culture is ar-SY, whose stock binder refused «254321.5».
- **A committee's closing** has no page (the field exists); deferred.
- **For the owner (the review):** a revision of a report from before PLAN-78 needs no new consent (P-10) and may carry an effect, while the
  old path had let such a report be made by the switch with no consent at all.


## Older tests adapted (meaning kept)

- `Fun004HealthPrivacyTests.Consent_required_for_clinical_action`: the rule reads the record's consents.
- `Phase4Tests`: the retirement file names its report; desk work and compensation publish; the two codes mapped; the stored numbers kept.
- `MedicalEmploymentEffectRulesTests`, `Sep061StatusSourceTests`: no status for any code (return to work included), no employment record,
  an Arabic line per code and no text from the message.
- `TerminalStatusSourceTests`: HR.Core's decision consumer no longer calls the status change (as the recommendation's never did).
- `MedicalCompensationRulesTests`: removed with its class.
- `Iam051ModuleFilterAndPoliciesTests`: `HrHealth.CommitteeAccess` joins the excluded policies' table.
- AC-SEP-61f: its consent has its document, its retirement and limited duties are committee decisions approved by the director; a
  committee's retirement still opens the Draft and a single recommendation and a committee's limited duties still open none.
- `MassAssignmentArchitectureTests` (hr-health ceiling 20 → 14), `OrgScopeCoverageTests` (hr-health 11 → 10).

## Defects seen for later plans

- **The recommendation's `Details`** is clinical free text in HR.Health's own table, shown on its page and editable; `Records.Archive`'s
  consumer of `IMedicalRecommendationIssued` and Compliance's finding still read its other members (PLAN-79, PLAN-81).
- **`MedicalRecordsController.Index`** and the other HR.Health lists are capped at one page with no search; a busy agency outgrows them.
- **The old committee pages of the retirement files and the status entries** (`HealthExtendedControllers.cs`) still bind entities and
  carry the non-clinical write policy (IAM-F, PLAN-79).
- **«Acceptance images» is at its 25-minute limit**: 24 minutes of build on both of PR #85's runs (18.5 and 20.5 on the plans before),
  cut each time while saving or uploading; a rerun passed (17 minutes). The limit or the build needs a look.
- **A deploy can take the demo down when the recreated RabbitMQ answers its health check slowly**: `rabbitmq-diagnostics ping` has 5 s,
  and under the bootstrap's load it took longer, so compose left the services created and not started (about 10 minutes on
  2026-12-23, until RabbitMQ turned healthy and the same deploy was run again).
- **`docs/QUERY_EXPORT_INVENTORY.md` was stale** for many plans (regenerated here); no CI step checks it.
- **Two test-rewritten reports** (`testdata/iam001/out`, `testdata/prod001/out`) are rewritten by the unit suite on every run; a commit
  that stages `testdata/` whole picks them up.

## For the plans after

- **PLAN-79** (the clinical policy and the scope on the remaining pages, messages without text, encryption): done here — the committees'
  and reports' pages under `HrHealth.CommitteeAccess`, `IMedicalDecisionIssued.Notes` sent empty, HR.Core's history rows without the
  message's text. Left: the periodic checks', status entries' and retirement files' pages, the recommendation's `Details` (still clinical
  text in HR.Health's own table), field encryption.
- **PLAN-81** (the archive): `MedicalDecisionIssuedArchiveConsumer` still archives the decision (now with empty notes); a revision's message
  has no archive consumer.
- **LVA-G and TBH-J**: sick leave and the committee — the committee, its quorum and the director exist to be reused.
- **TBH-I**: retirement, pension and insurance — a health retirement file now names its report and is marked withdrawn by a revision.
- **PLAN-83**: the items of `reports/wave2a-deferred.md` (PLAN-78's section: nine items).
