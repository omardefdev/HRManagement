1. AC-30a: a citizen applies on the seeded requisition REQ-2026-A-CX01 through the gateway (/careers/{posting}) with email +
   notification consent (documents: AC-30c) → RecruitmentApplication Submitted at once, IntakeChannel Public, linked to the
   citizen row; central-a sees it in RecruitmentApplications?RequisitionId=….
   FIX-CAREERS-REF: the confirmation page's badge shows the reference number (read from the page, then checked against the
   citizen row); a reload of the page shows it no more and says so; a second apply with the same national id is refused
   with «تم تقديم طلب سابق لنفس الوظيفة بهذا الرقم الوطني.» on the posting page it lands on, and nothing is saved.
2. AC-30b: central-a rejects with a note. The citizen signs in on /careers/my (reference + national id → one-time code read
   from the FileDrop file of key otp:{challengeId}:Email) → «غير مقبول» and «يمكنك الاستئناف حتى …»; /careers/track shows
   «غير مقبول».
3. AC-30h: the candidate files the appeal from /careers/my → RecruitmentAppeals row FiledBy Candidate, Pending; listed for HR.