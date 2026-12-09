-- AC-08 (PLAN-68, D-68-4): the employee record from before the tenant migration, on the PLATFORM tenant and with no org unit,
-- that scripts/assign-tenants.ps1 must quarantine. No interface makes such a record on purpose: the API stamps every new
-- employee with its tenant and a unit. Applied only by scripts/acceptance-apply-fixture.ps1, which passes every value as a
-- psql variable; a new employee id and national number for each run, so the scenario repeats without resetting anything.
-- Variables: employee_id, tenant_id, national_id, national_id_hash.
begin;
select set_config('app.current_tenant', :'tenant_id', true) is not null as tenant_set;
insert into "Employees" (
    "Id", "TenantId", "NationalId", "NationalIdHash", "FirstName", "LastName", "FullName",
    "BirthDate", "Gender", "MaritalStatus", "CurrentStatus", "Cadre", "WorkScheduleMode",
    "CreatedAt", "UpdatedAt"
) values (
    :'employee_id', :'tenant_id', :'national_id', :'national_id_hash', 'orphan', 'acceptance', 'orphan acceptance',
    '1990-01-01T00:00:00Z', 0, 0, 0, 0, 0, now(), now()
);
commit;
