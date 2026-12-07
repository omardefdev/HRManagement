1. platform-admin POST /api/hr-core/api/onboarding/agencies/apply?dryRun=true with the acceptance manifest → 200, and the gateway's
   audit holds the request.
2. Negative: central-a (hr-core) → the same request → 403.
3. Negative: apply-file → 404 for central-a, whom the gateway lets through to HR.Core, which has no such route any more.