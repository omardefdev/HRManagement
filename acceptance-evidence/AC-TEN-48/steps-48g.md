1. central-a evaluates the creation of a privileged asset in agency A: the national R-PRIV-CODE matches and selects ASSET-PRIVILEGED (agencies did not see it before PLAN-48).
2. svc-admin-logistics generates an ordinary and a privileged tag in agency A: AH-YYYY-###### and VIP-YYYY-######.
3. By psql: the two issuances have different sequence scopes, the privileged one keyed by ASSET-PRIVILEGED.