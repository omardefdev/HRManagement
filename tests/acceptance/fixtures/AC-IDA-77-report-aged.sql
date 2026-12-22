-- AC-IDA-77d (PLAN-77, P-9, D-77-4): time passes for the urgent report of one of the class's own cards. The card office records a report's
-- time when it is made, its deadline is real time (4 hours, stored on the card with the report), and no interface dates a report into the
-- past. This moves the report of the class's own card back by the given hours, so the home page marks it past its deadline. Only an open
-- report (the card not revoked) of the given card in the given agency is touched; the revocation stays the product's. Applied only by
-- scripts/acceptance-apply-fixture.ps1 (through scripts/acceptance-ida077-age-report.ps1), as idcard_db's migrator, every value a psql
-- variable.
-- Variables: tenant_id, card_id, hours.
begin;
select set_config('app.current_tenant', :'tenant_id', true) is not null as tenant_set;
update "IssuedCards"
   set "UrgentReportedAt" = "UrgentReportedAt" - make_interval(hours => (:'hours')::int)
 where "Id" = :'card_id'::uuid
   and "TenantId" = :'tenant_id'::uuid
   and "UrgentReportedAt" is not null
   and "Status" <> 3;
commit;
