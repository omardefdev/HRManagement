# PLAN-77 — the card's journey: one door with its message, one active card, every step from the page, a hire without a card (IDA-C)

**The plan file `docs/acceptance-plans/PLAN-77-ida-card-journey.md` was not in the repository** (neither on `origin/main` nor in the tree):
the prompt (`docs/acceptance-plans/execution/PLAN-77-AGENT-PROMPT.md`) was the specification. Built in the build-phase form; the gate is the
PR's CI run. Progress, timings and decisions: `reports/plan77-progress.md`.

## For the owner

**What changes for the card office.** A card is made in one place only: an approved request's page, where the office chooses the design
and presses «معالجة الطلب وإصدار البطاقة». The old «إصدار» page is gone. The card's page shows each step in the state that accepts it:
printing; delivery to the holder or to a proxy (his name and what proves his authority) with a receipt's text or file; a loss with its
reason; «طلب بطاقة بديلة»; revocation with a reason; an urgent report and the urgent revocation. The office's home page
(«بلاغات الإبطال العاجل») lists the open urgent reports and marks those past their four hours «تجاوز المهلة». A request is cancelled only
with its reason and then shows «ملغى» with it.

**What changes for a hire.** Issuing the new employee's card completes the hire's identity item within a minute (the card's serial is its
evidence). Where the agency issues no card for the category, a management approver completes the item on the hire's checklist page with
an evidence reference and a reason; the hire's maker cannot.

**The rules as built, for your word:**
1. **In service, for a card:** Active, on leave, seconded — **and an employee whose appointment is still being completed
   (PendingActivation)**. A recruitment hire stays PendingActivation until the hire, whose identity item needs the card, is complete; without
   this every recruitment hire would stop at its card. Suspended, separated in any way, dead, merged and anonymised employees get no card
   and no replacement. HR.Core is asked at the issue and at a replacement's request; when it does not answer, the step is refused.
2. **One door:** a card only from a request approved in HR.Core's engine, and none while the employee holds an active card unless the
   request replaces it.
3. **Validity:** the design's days; **60 months** for a design that sets none (its page says so).
4. **A lost card stays lost until its substitute is issued**, then it is revoked («استُبدلت ببطاقة …»); an expired one stays expired.
5. **Every revocation has a reason**, with who and when; the message `ICardRevoked` carries a code, never the text.
6. **The urgent deadline: 4 hours** from the report the card office records.
7. **A hire's identity item by hand:** a management approver (admin or hr-management-approver), with evidence and a reason.
8. **The duplicates' rule:** where an employee held more than one active card, the migration kept the newest (by the issue's time, then by
   id) and revoked the others with the reason «بطاقة نشطة مكررة — أُبطلت عند فرض بطاقة نشطة واحدة».

**What the demo's migration does** (read on the demo before the deploy, running e4dd032ea215): 36 duplicate active cards of two
employees are revoked by the rule — employee `002261f6…` held 35 active cards (the leftovers of AC-OPS-38's server check; card
`3ff68086…` stays), employee `01b28b6e…` (the demo user e2e-er-investigator) held 3 (`61c8751f…` stays); 30 cards get an expiry; no serial
repeats. Five hires have their identity item open, and each employee already holds an active seeded card — **for you or a
management approver to complete on the hire's checklist page («إكمال بند الهوية يدوياً»), citing the card's serial:** transaction
`57123a1f…` (InProcess) — card IDC-000245; `941432e7…` (Submitted) — IDC-000175; `b5140e46…` (Approved) — IDC-000035; `b61daf93…`
(PendingApproval) — IDC-000140; `df8c586e…` (UnderReview) — IDC-000070. Nothing is completed, revoked or
issued by hand on the demo.

**Results before the push.** One prod-like stack on this machine: `acceptance-job: PASS` — prodLike-main 12/12 (AC-IDA-77a–f and
AC-POL-49), AC-INT-37 8/8, AC-WF-46 9/9, AC-SEP-62 8/8, AC-SEP-63 8/8, AC-WF-46j 1/1. The reference check (a read-only subagent) found no
wrong reference; an independent review found one serious defect — the card had no concurrency token, so two steps on one card at once
could overwrite each other and publish a second `ICardRevoked` — fixed with xmin on the card and a refusal by text in every step, with a
PostgreSQL test; and four smaller ones, fixed (an expired card's report no longer stays overdue; the replacement button only when
accepted; Edit only on an active card; the right text for a request processed twice at once). The PR's CI run is the gate.

**Defects seen for later plans.** A lost card stays lost when its employee later gets a new (not a replacement) card: it is never
revoked and no `ICardRevoked` is sent (IDA-D or IDA-I). An Admin who made a hire can complete its identity item by hand: the policy
decides, not a comparison of people (the hire's record names no maker when the bus opens it). The machine's battery: the session stood
still 14 minutes at 30 % (unplugged), and the network dropped once.

## What was built

- **P1.1** HR.Core `GET api/internal/employees/{id}/status` (status only; 404 for an id that is nobody's) under its own policy
  `HrCoreEmployeeStatusS2S` (svc-idcard alone, `hr-core.lookup`); svc-idcard gains that scope and that one call in the wiring matrix and
  what it renders, compose and k8s. IDCard's client fails closed (5 s).
- **P1.2** `CardIssuanceService.IssueFromRequestAsync`, the only place a card is made: each refusal by name; the serial from HR.Core's code
  service, the expiry from the design (Damascus day), the replaced card revoked first, the card, the request Processed, its checklist
  (Designed, Issued) and `ICardIssued`, in one transaction. `IssuedCards/Create` removed; the edit form carries neither the employee nor
  the status; the automatic draft has its checklist; a new request is refused at submission while the employee holds an active card.
  Migration `IDA077_CardUniqueness`: the data step (FORCE lifted and restored), then the partial unique index (one active card per
  employee in an agency) and the serial's unique index. A separation's compensation gives a card back only while no other is active.
- **P2** `CardLifecycleService` for every step and `CardExpiryJob` (daily, per agency); `ICardRevoked`; the card page's buttons by state;
  the home page's urgent list; the cancellation with its reason.
- **P3** `HireWizard/CompleteIdentityStep` (HrManagement.Approve, the gateway's rule beside Step3Approve, the form on Step2);
  `HireCaseSupport.MarkIdentityIssuedAsync` (no caller) removed.
- **P4** `AcIda77CardJourneyTests` a–f (prodLike main, required), the fixture `AC-IDA-77-report-aged` and its runner, `AcIda77VpsChecks`
  (four read-only checks); unit tests (issuance, renewal, steps, the hire's rule) and PostgreSQL tests as `idcard_app` under FORCE with the
  real bus outbox (twice at once, two requests at once, a replacement of an active and of a lost card, the data step on planted rows and
  a second run, a repeated serial failing the migration, the expiry pass, the compensation beside a newer card).

## Where this prompt departed from the plan's text

| Departure | Outcome |
|---|---|
| The plan file absent | This prompt was the specification. |
| One door, not two | `IssuedCards/Create`, its view and form members removed; AC-WF-46c proves the old address issues nothing. |
| No «ترحيل» flag | None added; an employee from before the system gets an ordinary request; existing cards come with PLAN-82. |
| `CardDesign.ValidityDays` kept | No `ValidityMonths`; 60 months (`IdCard:DefaultValidityMonths`) for a design with none. |
| Duplicates by a rule | The migration keeps the newest; the demo's list is below. |
| «In service» from HR.Core | Asked at the issue and at `Renew`; **PendingActivation admitted** (see rule 1); an open separation is not asked. |
| The urgent path in two steps | Report (4 h stored on the card), then revocation; one click with a reason does both. |
| `ICardRevoked` | Staged by `Revoke`, the urgent path and a replacement's issue; the separation's party publishes nothing new. |
| A cancelled request keeps PLAN-46's flag | No new status; «ملغى» shown from the flag. |
| The hire's item by role | `HrManagement.Approve`; the maker (hr-contracts) is refused at the gateway. |
| No re-publication for stuck hires | None; they are completed by the same governed action (list below). |
| «Out of service» in the browser by a hand-made suspension | AC-IDA-77f; a separated one by unit test (every terminal status). |
| No new browser journey | Every step posted through the form its page renders; a browser tour is on the deferred list. |
| Time by one indexed fixture | `AC-IDA-77-report-aged` moves the class's own report back five hours. |
| No evidence committed | AC-IDA-77's evidence of record is the folder in the PR's last green run's artifact. |

## Older tests adapted (meaning kept)

`CrossServiceJourney.CardDraftAsync` hires its employee by HR.Core's form (AC-WF-46a, b, j, AC-POL-49c and the leaver fixture issue for
someone in service) and every processing chooses a design; AC-WF-46c renews a card of its own and proves the old address issues nothing;
AC-INT-37c proves the serial through the processing; the leaver fixture reports the loss through its form with a reason;
`AcOps38VpsDemoDefectChecks` and `AcWf46VpsChecks` issue for a real demo employee as a replacement of his active card. Unit and
integration: `Wf046CardIssuanceArchitectureTests` names the one place; `Wf046HrCoreSideTests` reads the service's unit of work;
`Ops038DemoDefectTests`' two card tests drive the service; `OutboxPublishArchitectureTests` lost IssuedCardsController; PLAN-49's catalog
names the service as the call site.

## For the plans after

- **IDA-D** (custody and access at separation and transfer): the card's revocation at a separation stays the party's; a transfer needs
  no new card unless the agency changes.
- **IDA-F** (roles and separated duties in the card office): today the same role reports and revokes; the urgent path records who did each.
- **IDA-I** (printing, verification, doors): `ICardRevoked` (card, employee, serial, time, reason code) is the message a door or a
  verification service needs; a separation's compensation gives a card back with no message.
- **PLAN-82** (import): existing cards come in through the import, under the two indexes.
- **PLAN-83**: the deferred items in `reports/wave2a-deferred.md` (PLAN-77's section).
