-- AC-OPS-69h (PLAN-69, P-14): one row of an agency that no registry knows, in it_infra_db's SeedPackReceipts (a table under
-- row-level security), so scripts/ops069-rls-readiness.ps1 must stop and name the table and its count. No interface writes a row of an
-- unknown agency on purpose. Applied only by scripts/acceptance-apply-fixture.ps1, as it_infra_db's migrator, every value a psql
-- variable; AC-OPS-69-unknown-agency-row-remove takes the row away in the same scenario.
-- Variables: tenant_id.
begin;
select set_config('app.current_tenant', :'tenant_id', true) is not null as tenant_set;
insert into "SeedPackReceipts" ("TenantId", "ServiceName", "PackId", "Version", "Fingerprint", "Status", "EntityCountsJson", "AppliedAt")
values (:'tenant_id', 'ops069-readiness-probe', 'ops069-probe', '1', 'probe', 'Applied', '{}'::jsonb, now());
commit;
