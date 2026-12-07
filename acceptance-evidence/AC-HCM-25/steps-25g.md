Live facts on the running stack (WorkflowPackSeeder.RetireAsync, and PLAN-47's seed change set
POL-2026-10-30-RETIRE-R-REC-HIRE, which publishes a new version without the rule instead of rewriting it):
1. R-REC-HIRE is absent from the effective Core.Recruitment version; R-REC-ORG and R-REC-HIRE-OFFER are in it.
2. RECRUITMENT-HIRE is unpublished with ValidTo set.
3. No RecruitmentApplication workflow instance is in progress (hires on this stack — AC-HCM-22a/30/33c — started none).
The Enforce-mode hire itself (fresh DB, pre-PLAN-25 DB with rule + published definition + binding, static fallback)
is proven by Hcm025RecruitmentHireRetiredTests (unit) — Enforce is not the deployed mode (Production = Shadow).