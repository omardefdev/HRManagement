-- AC-OPS-69h (PLAN-69, P-14): removes the row AC-OPS-69-unknown-agency-row planted, so the stack is ready again after the scenario.
-- Applied only by scripts/acceptance-apply-fixture.ps1, as it_infra_db's migrator, every value a psql variable.
-- Variables: tenant_id.
begin;
select set_config('app.current_tenant', :'tenant_id', true) is not null as tenant_set;
delete from "SeedPackReceipts" where "TenantId" = :'tenant_id' and "ServiceName" = 'ops069-readiness-probe';
commit;
