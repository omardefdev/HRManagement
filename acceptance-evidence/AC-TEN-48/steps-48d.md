1. By psql: agency B has no Core.Recruitment template.
2. b-approver reads GET api/policies/snapshots/Core.Recruitment: the national rules, every one of origin National.
3. outsider-b (agency B's hr-core user; the gateway does not route an approver to evaluate) evaluates a publish of an unapproved requisition: denied by the national R-REQ-PUBLISH-DENY, with its reason.