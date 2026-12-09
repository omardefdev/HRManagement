# Planted false evidence (PLAN-65, AC-V1-65d)

Files that show each pattern the guards forbid. They are never compiled or run (the `.txt` suffix keeps them out of every
project and script scan); the guards' own negative tests read them and must turn red on each:

| File | Guard | Pattern |
|------|-------|---------|
| `ConstantDbCheckSample.cs.txt` | `AcceptanceSkipPatternArchitectureTests.Evidence_values_come_from_what_the_test_read` | a db-check, after or audit value that is a literal boolean or a fixed seed id |
| `TautologySample.cs.txt` | `AcceptanceSkipPatternArchitectureTests.No_test_project_asserts_a_tautology` | `\|\| true`, `\|\| response.Status == 200`, `Consumed \|\| Published` |
| `UntaggedRequiredSample.cs.txt`, `ci-scope-planted.json` | `Required_classes_and_the_attribute_agree_with_the_ci_scope`, `Every_acceptance_class_names_its_plan_and_wave_one_classes_their_wave` | a required class without `[RequiredAcceptance]`, a tagged class the scope does not list, missing Plan and Wave traits |
| `acceptance-planted-sql-write.ps1.txt` | `AcceptanceScriptSqlWriteTests.The_guard_is_red_on_the_planted_script` | a scenario script that resets a state with `UPDATE` and `DELETE` |
| `VpsUndeclaredWriteSample.cs.txt` | `VpsCheckWriteDeclarationArchitectureTests.The_guard_is_red_on_a_planted_check_that_writes_undeclared` (PLAN-68) | a server check that posts with no `[VpsWrites]`, and one that writes a table its declaration does not name |
