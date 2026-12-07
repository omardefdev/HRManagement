1. Fixture: two law50 copies. Each copy's medical record is the one HR.Health opened for the new employee (EmployeeCreated);
   a-clinician makes it from MedicalRecords/Create only if none came within 30 seconds, and records its consent on the
   record's page (RecordConsent). Each copy has one active medical record.
2. a-health records a committee report «Retirement» for copy 1 (MedicalCommitteeReports/Create) → within 30 seconds a Medical
   Draft for him, its source the report (SourceKind Health); HR.Core keeps him Active.
3. Negatives on copy 2: a-clinician's single «Retirement» recommendation, his «LimitedDuties» recommendation, and a-health's
   committee «LimitedDuties» → no separation record, Active.
4. Cleanup: the Draft cancelled with a reason.