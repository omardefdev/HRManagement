-- AC-LVA-71h (PLAN-71, P-10, P-11): two leave requests of a test employee of agency A in the shape the data from before PLAN-71 holds and no
-- interface makes any more — neither has a service transaction of its own. One is approved, of a type without a balance (so its only
-- problem is the missing transaction): the integrity report must list it and two people repair it. One is pending: its approval must be
-- refused before anything is claimed. Applied only by scripts/acceptance-apply-fixture.ps1 (through scripts/acceptance-lva071-integrity.ps1),
-- as hr_contracts_db's migrator, every value a psql variable.
-- Variables: tenant_id, employee_id, org_unit_id, approved_id, approved_start, pending_id, pending_start.
begin;
select set_config('app.current_tenant', :'tenant_id', true) is not null as tenant_set;
insert into "LeaveRequests" ("Id", "TenantId", "EmployeeId", "OrgUnitId", "LeaveType", "StartDate", "EndDate", "DurationDays", "Status", "Notes", "CreatedAt", "UpdatedAt")
values (:'approved_id', :'tenant_id', :'employee_id', :'org_unit_id', 'Other', :'approved_start', :'approved_start', 1, 'Approved',
        'AC-LVA-71h: approved without a transaction', now(), now()),
       (:'pending_id', :'tenant_id', :'employee_id', :'org_unit_id', 'Annual', :'pending_start', :'pending_start', 1, 'Pending',
        'AC-LVA-71h: pending without a transaction', now(), now());
commit;
