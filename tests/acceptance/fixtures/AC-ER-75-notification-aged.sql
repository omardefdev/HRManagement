-- AC-ER-75c, AC-ER-75d (PLAN-75, P-10): time passes for one of the class's own notified disciplinary decisions. The product stores the
-- appeal's deadline at the notification (the notification's day plus Discipline:AppealWindowDays) and never shortens a window; no
-- interface moves a notification into the past. This moves the decision's notification day and its deadline back by the window and a
-- day, so the deadline is yesterday: the finality job's next pass makes it final, and an appeal is refused as late. Only a decision that
-- is notified is touched. Applied only by scripts/acceptance-apply-fixture.ps1 (through scripts/acceptance-er075-age-notification.ps1),
-- as compliance_db's migrator, every value a psql variable.
-- Variables: tenant_id, action_id, window_days.
begin;
select set_config('app.current_tenant', :'tenant_id', true) is not null as tenant_set;
update "DisciplinaryActions"
   set "NotifiedOn" = "NotifiedOn" - (:'window_days')::int - 1,
       "AppealDeadline" = "AppealDeadline" - (:'window_days')::int - 1
 where "Id" = :'action_id'::uuid
   and "TenantId" = :'tenant_id'::uuid
   and "DecisionState" = 2;
commit;
