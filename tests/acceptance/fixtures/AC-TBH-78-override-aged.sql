-- AC-TBH-78b (PLAN-78, P-11, D-TBH-3): time passes for the emergency override of one of the class's own recommendations. HR.Health records an
-- override's time when it is used, its review's deadline is real time (HrHealth:EmergencyOverride:ReviewHours, 72, stored on the override
-- with it), and no interface dates an override into the past. This moves the override and its deadline back by the given hours, so the
-- overrides' list marks it past its deadline. Only an override with no review, of the given recommendation in the given agency, is
-- touched; its review stays the product's. Applied only by scripts/acceptance-apply-fixture.ps1 (through
-- scripts/acceptance-tbh078-age-override.ps1), as hr_health_db's migrator, every value a psql variable.
-- Variables: tenant_id, recommendation_id, hours.
begin;
select set_config('app.current_tenant', :'tenant_id', true) is not null as tenant_set;
update "EmergencyOverrides"
   set "UsedAt" = "UsedAt" - make_interval(hours => (:'hours')::int),
       "ReviewDueAt" = "ReviewDueAt" - make_interval(hours => (:'hours')::int)
 where "RecommendationId" = :'recommendation_id'::uuid
   and "TenantId" = :'tenant_id'::uuid
   and "ReviewedAt" is null;
commit;
