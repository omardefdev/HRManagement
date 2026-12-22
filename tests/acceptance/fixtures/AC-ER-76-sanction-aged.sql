-- AC-ER-76c, AC-ER-76d (PLAN-76, P-11): time passes for one of the class's own disciplinary sanctions in force. HR.Core stores a sanction's
-- dates when the effect arrives (the effect's day, a suspension's last day, the blocks' last days, the erasure's day, all from the effect's
-- day) and no interface dates a sanction into the past. This moves every date of the class's own sanction row back by the given days, so a
-- suspension's last day has passed (the return job's next pass brings the employee back) or a promotion's block has ended. Only a row of the
-- given decision in the given agency is touched; its suspension's return and an appeal's marks stay the product's. Applied only by
-- scripts/acceptance-apply-fixture.ps1 (through scripts/acceptance-er076-age-sanction.ps1), as hr_core_db's migrator, every value a psql
-- variable.
-- Variables: tenant_id, action_id, days.
begin;
select set_config('app.current_tenant', :'tenant_id', true) is not null as tenant_set;
update "ActiveSanctions"
   set "EffectFrom" = "EffectFrom" - (:'days')::int,
       "SuspensionLastDay" = "SuspensionLastDay" - (:'days')::int,
       "PromotionBlockedUntil" = "PromotionBlockedUntil" - (:'days')::int,
       "RaiseBlockedUntil" = "RaiseBlockedUntil" - (:'days')::int,
       "ErasureDueOn" = "ErasureDueOn" - (:'days')::int
 where "ActionId" = :'action_id'::uuid
   and "TenantId" = :'tenant_id'::uuid
   and "SuspensionEndedOn" is null
   and "EndedOn" is null;
commit;
