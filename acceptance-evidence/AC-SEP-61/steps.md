## 61a

1. Fixture: two copies of the law50 leaver template.
2. Negative: a-contracts-maker creates a Death for copy 1 with the death's date and no certificate number → Draft; his submission is
   refused («رقم شهادة الوفاة وتاريخها مطلوبان عند التقديم.») and the record stays Draft, with no instance.
3. He creates a Death for copy 2 with the certificate's number and date, effective that date (today in Damascus) → Draft, its rule
   ApprovedInterim; he submits it → PendingApproval with an instance of SEPARATION-APPROVAL (a death takes the standard chain).
4. Cleanup: both records cancelled with a reason (the pending one withdrawn first); the templates unchanged.

## 61b

1. Fixture: a copy of a-leaver-53 (its own record classified law53, no contract) and a copy of a-leaver (law50, a Pending contract).
2. a-contracts-maker creates an EndOfContract for the law53 copy → Draft, its rule ApprovedInterim.
3. Negative: he creates an EndOfContract for the law50 copy → refused on the form with «نوع الإنهاء (انتهاء عقد) غير مسموح لنظام
   الخدمة (القانون الأساسي للعاملين في الدولة).»; no separation record and no separation transaction for him; his contract Pending.
4. Cleanup: the law53 record cancelled with a reason; both templates unchanged.

## 61c

1. Fixture: two law50 copies. Away from Damascus's midnight (the notice is judged on its date at the creation).
2. a-contracts-maker creates a Resignation for copy 1 effective today + 30 days in Damascus (the boundary), with its letter's
   reference → Draft; he submits it → SEPARATION-APPROVAL.
3. Negative: a Resignation for copy 2 effective today + 5 days without a reason → refused on the form, no record. With a reason of
   20 characters or more → Draft with the reason kept; submitted → SEPARATION-APPROVAL-SENSITIVE, whose steps include compliance.
4. Cleanup: both records withdrawn and cancelled with a reason.

## 61d

1. Fixture: a law50 copy (Active).
2. central-a opens his Employees/Edit page: the status list offers no Terminated, Retired, Resigned or Deceased.
3. Negative: he posts the page's own form, as rendered, with CurrentStatus=Terminated and the page's token → the page again, with
   «الحالات النهائية تأتي من رحلة إنهاء الخدمة فقط.» and a link to the separation wizard's first step for this employee; the
   employee stays Active, with no new status history row.

## 61e

1. a-disciplined's pay profile: active; its row's checksum.
2. a-compliance creates a Dismissal for his employee on DisciplinaryActions/Create (which submits it to DISCIPLINARY-APPROVAL);
   a-compliance-2 approves step 1 and a-management-approver step 2 from HR.Core's inbox → the action Approved.
3. Within 30 seconds of the approval: one separation record of type Disciplinary, Draft, SourceKind Compliance, its source the
   action, «DisciplinaryAction:<id>»; its page flags «تحقق من نهائية القرار».
4. The pay profile's row unchanged, active. A regular payroll run of the class's month (the months registry's AC-SEP-61 window,
   after the payroll classes' regime precondition) is created and calculated by payroll-processor: his employee has a line. The
   run is cancelled through the API.
5. Negative: IDisciplinaryActionTaken for the same action again, with a new message id → still one record.
6. Cleanup: the Draft cancelled with a reason; the profile still active.

## 61f

1. Fixture: two law50 copies. Each copy's medical record is the one HR.Health opened for the new employee (EmployeeCreated);
   a-clinician makes it from MedicalRecords/Create only if none came within 30 seconds, and records its consent on the
   record's page (RecordConsent). Each copy has one active medical record.
2. a-health records a committee report «Retirement» for copy 1 (MedicalCommitteeReports/Create) → within 30 seconds a Medical
   Draft for him, its source the report (SourceKind Health); HR.Core keeps him Active.
3. Negatives on copy 2: a-clinician's single «Retirement» recommendation, his «LimitedDuties» recommendation, and a-health's
   committee «LimitedDuties» → no separation record, Active.
4. Cleanup: the Draft cancelled with a reason.

## 61g

1. The separation records' count, and separation_inbound_rejected_total's Judicial series on hr-contracts-web's /metrics.
2. a-compliance creates a legal case (LegalCases/Create) and closes it on its page → Closed; within 30 seconds no new separation
   record, the Judicial series unchanged. The close posted again (the page's token) → still Closed, the row unchanged.
3. Negative: an ILegalJudgmentIssued with an empty employee (as the close published it before PLAN-61) → no record; the counter's
   {source="Judicial",reason="EmployeeMissing"} rose by one.

## 61h

1. a-disciplined's active profile closed as HandleDisciplinaryActionHandler closed it before PLAN-61 — inactive, its end now, and a
   dismissal marker of its own (the class's second named SQL allowance: the code that did it is gone; the migration's half of
   AC-SEP-61h is Sep061MigrationPostgreSqlTests').
2. payroll-approver: GET api/payroll/disciplinary-deactivations lists the profile with the marker's action.
3. Negative: payroll-processor's restore → 403; the profile still closed.
4. payroll-approver restores it with a reason of 20 characters or more → active again, no end; a history snapshot of the closed
   profile with the reason; an audit entry DisciplinaryDeactivationRestore; the report no longer lists it.
5. Cleanup: a run that fails in between restores the profile, so it is active at the end of every run.