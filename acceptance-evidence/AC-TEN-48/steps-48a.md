1. central-a previews a requisition for the next budget year, an offer and a citizen reference: REQ-<budget year>-#####, OFF-YYYY-#####, CIT-YYYY-######.
2. By psql: every requisition and offer number of agency A and every citizen reference issued on this stack has its prefix; no issuance starts with '-'.
3. GET /ui/hr-core/CodePolicies as central-a: the national templates carry the «وطني (موروث — للقراءة)» badge.
4. After the run, scripts/ten048-find-prefixless-codes.ps1 checks every number column of the stack (the job's evidence).