## 63a

1. Fixture: a copy of a-leaver; a vacant graded BR1 position occupied by it (the fixture's named SQL allowance, with its Occupied version).
2. Its separation (Termination, today) approved, decided, notified and executed by a-contracts-checker on PLAN-60's path → Completed.
3. HR.Core's party vacated the position: Vacant, no occupant, its open version Vacated with the decision's number as its reference;
   the item HrCoreUpdated completed with hrcore:vacated:{position}; the copy Terminated, its eligibility RequiresReview.
4. central-a creates a vacancy requisition on the position (RecruitmentRequisitions/Create) → Draft.
5. Cleanup: the requisition cancelled by central-a with a reason; the copy's Keycloak user disabled.

## 63b

1. Fixture: a copy made by the hire path (AC-HCM-29's hire through its saga: a funded position, an active contract with the offer's
   salary, an active priced pay profile); its account; its history (a card reported lost beside an active one, a custody returned
   with proof, an IT permission revoked); its requests (a pending leave, an approved leave after the effective date, a pending
   advance); an active insurance card.
2. hr-health-web stopped; the separation (Termination, today) approved, decided, notified and executed → every other party acknowledges.
3. a-contracts-checker cancels it on the record's page with a reason → Compensating (its actor and time recorded), then Cancelled.
4. Then: the pay profile active again with its amount; the contract as before; the position occupied by the copy; the old lost card
   Lost and the other Active; the custody still returned; the permission still revoked (no marker); the pending leave and advance
   Pending; the approved leave stays cancelled and is listed for re-entry on the separation's transaction; the transaction Cancelled.
5. Negative: no ISeparationCompleted in the whole path — HR.Core's status unchanged with no last separation recorded; the login
   restored and still restored later (Auth.Directory's safety net never ran).
6. hr-health-web started → its held execution runs and is answered with its compensation (two inbox records); its card as before.

## 63c

1. Fixture: a copy with an active card (IDCard's approval path) and an active insurance card.
2. hr-contracts-web recreated with docker-compose.acceptance-sep062-timeout.yml (one-minute timeout); hr-health-web stopped.
3. The separation executed; once IDCard acknowledged (the card Revoked), idcard-web stopped and the separation cancelled on the
   record's page → the compensation waits for IDCard and times out into its intervention: the record AwaitingIntervention, the
   saga AwaitingIntervention with IsCompensating kept and the compensation's timeout as its reason.
4. The intervention resumed while idcard-web is still stopped → the record and the saga Compensating again.
5. idcard-web started → IDCard's compensation completes → Cancelled; the card Active again.
6. Negative: from the cancel on, the record is never Executing and the saga never AwaitingParties (every state polled is kept).
7. hr-health-web started → its held execution answered with its compensation (the insurance card changed and back as before);
   hr-contracts-web recreated as its files define it.

## 63d

1. Fixture: a copy. Its separation (Termination, today) approved, decided and notified while the copy is Active.
2. The copy Retired by the scenario's named SQL allowance (RetiredAllowanceAsync).
3. a-contracts-checker executes → HR.Core's party checks the status before it acknowledges and faults with «لا يمكن تطبيق إنهاء الخدمة
   في HR.Core: حالة الموظف «Retired» لا تنتقل إلى «Terminated».»; the record AwaitingIntervention; the intervention names HR.Core
   and carries the message; HrCoreUpdated not completed; the copy still Retired.
4. Cleanup: a-contracts-checker cancels through the intervention with a reason → the compensation runs → Cancelled.

## 63e

1. Fixture: a copy with a pending leave, an approved leave starting after today (its balance debited) and a pending advance.
2. Its separation (Termination, today) approved, decided, notified and executed → Completed.
3. The three requests Cancelled with this separation's marker and «إنهاء خدمة»; the balance's used days back to 0; Payroll's inbox
   holds one more ILeaveCancelled; PendingRequestsClosed completed with contracts:leave=2:advance=1.

## 63f

1. Fixture: three copies with their accounts. The eligible one is given an old role on the directory's own screen (AuthUsers/Edit by
   a-directory-checker, synced to Keycloak).
2. Each separated by the journey to Completed: a Retirement (→ Retired, Eligible), a Disciplinary on its sensitive chain
   (→ Terminated, RequiresReview), a Death with its certificate (→ Deceased, Ineligible).
3. An accepted application (AC-HCM-29's path); central-a links the eligible copy on the Hire page → Hired; the copy PendingActivation;
   its Keycloak user enabled with hr-employee and default-roles-* only (not the old role); its login restored; then the hire
   through its saga → Active.
4. A second accepted application. Negatives: the disciplinary copy's link refused (a review is missing); central-a's review
   refused (403); the death copy's link refused («لا إعادة تعيين لموظف متوفى.»), its status Deceased.
5. a-management-approver records the review on the employee's page with its reason → the disciplinary copy's link accepted
   (PendingActivation), then its hire through its saga → Active.
6. Cleanup: every copy's Keycloak user disabled.

## 63g

1. Fixture: a copy occupying a position (the class's allowance), with an active insurance card, and a second copy, the «someone else».
2. hr-health-web stopped; the separation executed → HR.Core's party vacated the position (hrcore:vacated:{position}).
3. The position given to the second copy (the scenario's named SQL allowance); the separation cancelled on the record's page.
4. → HR.Core's compensation faults with «المنصب أُسند لغيره أو له طلب شاغر مفتوح — يلزم تدخل»; the record AwaitingIntervention, the
   saga still compensating; the position still the second copy's.
5. Cleanup in the scenario: the other assignment undone (the allowance's undo), the intervention resumed → the position the copy's
   again, Cancelled; hr-health-web started → its held execution answered with its compensation.

## 63h

1. Fixture: a copy with an active insurance card.
2. hr-contracts-web recreated with the one-minute timeout; hr-health-web and records-archive-web stopped; the separation executed
   → the saga times out into its intervention, waiting for both.
3. hr-health-web started → its late acknowledgement recorded: HR.Health among the completed parties, only Records.Archive pending,
   the record still AwaitingIntervention; HR.Health's queue took the nine held commands (every party's command reaches every
   party's queue); the card cancelled with the separation's marker.
4. a-contracts-checker resumes the intervention → only Records.Archive is sent again: exactly one more command on HR.Health's
   queue (two if HR.Health were sent again), its card and its last change unchanged.
5. records-archive-web started → Completed; both services and hr-contracts-web restored.