## 10

Stage pol49: hr-core-web runs PolicyEngine:Core.Recruitment = Enforce (docker inspect).
1. central-a (author) opens agency A's override draft for Core.Recruitment and adds a Deny rule for SubmitForApproval on one free
   pool position only.
2. a-directory-checker (hr-admin: author and approver) also edits the draft, then publishes it -> 403 four-eyes (no one publishes
   a draft he edited); central-a's publish -> 403 (the approver's role only).
3. a-management-approver (another person) publishes it -> 200; hr_core_db: the version Published, its EffectiveFrom set.
4. central-a creates a requisition on that position and submits it: refused, the requisition stays a Draft with no workflow
   instance; the ledger row: Core.Recruitment, SubmitForApproval, Enforce, not allowed, the AC-10 rule matched.
5. Restore: central-a's draft without the AC-10 rules (the explicit withdraw-all draft when the override held nothing else),
   published by a-management-approver; hr_core_db: the AC-10 version's
   EffectiveTo is set by that publication. The requisition is cancelled.