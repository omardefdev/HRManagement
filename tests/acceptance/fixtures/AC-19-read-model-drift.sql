-- AC-19 (PLAN-68, D-68-4): the drift is the scenario. The reconciliation must find a read model whose fingerprint and schema no
-- longer match its source; no interface writes a wrong fingerprint on purpose. Applied only by
-- scripts/acceptance-apply-fixture.ps1, which passes every value as a psql variable.
-- Variables: read_model_id, tenant_id.
begin;
select set_config('app.current_tenant', :'tenant_id', true) is not null as tenant_set;
update "ReadModels"
set "LastFingerprint" = 'DEADBEEF', "Schema" = '{}'
where "Id" = :'read_model_id' and "TenantId" = :'tenant_id';
commit;
