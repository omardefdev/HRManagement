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