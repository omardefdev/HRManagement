## 49a-boot

1. scripts/pol049-outofscope-mode-boot-check.ps1 starts one more hr-core-web container of the stack with PolicyEngine__IT.Tickets=Shadow (docker compose run --no-deps).
2. That container exits with a code other than 0, and its output says «PolicyEngine:IT.Tickets must be Off: the domain is out of the policy engine's scope». The check runs before the migrations and the seeds, so the database is not touched.
3. The running hr-core-web is the same container, not restarted, and ready; the one-off container is removed.
4. Positive: that running service has modes for its governed domains and started: only a domain out of scope is refused.

## 49f

Stage pol49: docker-compose.acceptance-pol49.yml on a fresh prod-like stack (hr-core-web recreated with PolicyEngine:Core.Recruitment=Enforce and Seed:Pol49WeakOfferRule=true).
0. Asserted first: the running hr-core-web has PolicyEngine__Core.Recruitment=Enforce (docker inspect), the policy page shows the domain in Enforce, and the effective national recruitment version holds ACC-POL49-WEAK-OFFER at priority 1 (every offer issue -> RECRUITMENT-OFFER-APPROVAL).
1. central-a publishes two requisitions through their approvals (in Enforce: the requisition rule starts the workflow the service asked for). Test-only SQL ranks the candidates (ranking is AC-HCM-26's).
2. Positive: an ordinary offer for the first candidate is submitted: PendingApproval with one RECRUITMENT-OFFER-APPROVAL instance, and that instance is the one the policy's ledger row names (Mode Enforce, the weak rule matched).
3. Negative: an exception offer (merit override, which asks for RECRUITMENT-OFFER-OVERRIDE-APPROVAL) for the second candidate of the other requisition is submitted: the page says «السياسة اختارت مسار اعتماد غير مسموح لهذا الإجراء»; the offer stays a draft with no instance linked; the one instance of the offer is the policy's RECRUITMENT-OFFER-APPROVAL, Cancelled, completed, with the reason and both codes in its history; the ledger row names it; an audit row PolicyWorkflowCodeRefused is kept in the agency's tenant.
4. br1-mgr's inbox lists the ordinary offer and not the refused one. A second submission is refused the same way: two cancelled instances, none in progress.