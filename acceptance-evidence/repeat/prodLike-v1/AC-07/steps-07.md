Persona platform-admin. The example manifest (seed-packs/examples/agency-acceptance-test.json) renamed for this run:
agency agency-ac07-eacada, pack onb-ac07-eacada-v1.
1. POST api/hr-core/api/onboarding/agencies/apply?dryRun=true -> 200, and hr_core_db holds no tenant AGENCY-AC07-EACADA.
2. POST api/hr-core/api/onboarding/agencies/apply -> 200, alreadyApplied false: hr_core_db holds the tenant, one recorded application of the pack, and its org units.
3. POST api/hr-core/api/onboarding/agencies/apply again -> 200, alreadyApplied true: the same tenant, still one application and the same units (no duplicate).