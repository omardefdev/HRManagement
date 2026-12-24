# Acceptance fixtures (PLAN-68, D-68-4)

An acceptance scenario proves behaviour through the system's own interfaces. A SQL write is allowed only where no interface
makes a state on purpose, or where the write is the scenario itself; such a write lives here, as a named fixture, and nowhere
else.

- `index.json` lists every fixture: its file, its SHA-256 (of the text with LF line ends), its scenario, its database, the psql
  variables it takes, the script that applies it, the reason and the owner.
- `scripts/acceptance-apply-fixture.ps1` is the only way to apply one. It refuses a fixture the index does not list, a hash that
  differs from the index, and a variable the index does not name; it applies the fixture as the role that migrates the database
  on the stack; every value reaches the SQL as a psql variable (`:'name'`), never pasted into it; and it writes
  `fixture-<name>.json` (name, file, hash, database, role) into the scenario's evidence folder.
- `AcceptanceScriptSqlWriteTests` (unit project) holds the rule: no SQL write and no `.sql` file in any `scripts/**/acceptance-*.ps1`
  but this runner, every `.sql` file here listed in the index with its hash, and a write into a temporary table a script creates
  itself in the same SQL text (`create temp table`) is not a write into the system.

| Fixture | Scenario | Why no interface makes this state | Owner |
|---|---|---|---|
| `AC-08-pre-migration-orphan.sql` | AC-08: an employee record from before the tenant migration is quarantined by `assign-tenants.ps1` and reported by the reconciliation | The API stamps every new employee with a tenant and an org unit; a record on the PLATFORM tenant with no unit exists only in data from before the migration. A new employee id and national number for each run, so the scenario repeats on one stack without resetting a row. | PLAN-65 (AC-08); the fixture since PLAN-68 |
| `AC-19-read-model-drift.sql` | AC-19: the analytics reconciliation finds a read model whose fingerprint and schema no longer match its source, dry-run then live | The drift is the scenario itself; no interface writes a wrong fingerprint on purpose. | PLAN-65 (AC-19); the fixture since PLAN-68 |
| `AC-OPS-69-unknown-agency-row.sql` | AC-OPS-69h: the readiness script refuses a lab database holding one row of an agency no registry knows, naming the table and the count | No interface writes a row of an unknown agency on purpose. | PLAN-69 (AC-OPS-69h) |
| `AC-OPS-69-unknown-agency-row-remove.sql` | AC-OPS-69h: the planted row is taken away again, so the stack is ready after the scenario | The cleanup of the row above. | PLAN-69 (AC-OPS-69h) |
| `AC-LVA-71-approved-without-transaction.sql` | AC-LVA-71h: the integrity report lists an approved leave request with no service transaction of its own, two people repair it, and a pending one without a transaction is refused before anything is claimed | Every interface now creates a leave request with its own transaction; requests without one exist only in data from before PLAN-71 (the demo's seed holds 68). | PLAN-71 (AC-LVA-71h) |
| `AC-ER-75-notification-aged.sql` | AC-ER-75c, AC-ER-75d: the class's own notified disciplinary decision, its notification and deadline moved back by the appeal's window and a day — the finality job's next pass makes it final and publishes its effect once, and an appeal is refused as late | The window is real time (15 days, stored at the notification) and the product neither shortens it nor dates a notification before its approval; the window's arithmetic itself is proved with an injected clock on PostgreSQL. | PLAN-75 (AC-ER-75c, AC-ER-75d) |
| `AC-ER-76-sanction-aged.sql` | AC-ER-76c, AC-ER-76d: the class's own disciplinary sanction in force, its dates moved back by the days the scenario names — the return job's next pass ends a suspension whose last day has passed, and a promotion's ended block refuses no more | A sanction's periods are real time, stored from the effect's day when it arrives, and no interface dates a sanction into the past; the periods' arithmetic itself is proved with an injected clock on PostgreSQL. | PLAN-76 (AC-ER-76c, AC-ER-76d) |
| `AC-IDA-77-report-aged.sql` | AC-IDA-77d: the urgent report of the class's own card moved back by the hours the scenario names — the card office's home page marks it «تجاوز المهلة» | A report's deadline is real time (4 hours, stored on the card with the report) and no interface dates a report into the past; the deadline's arithmetic at its exact hour is proved with an injected clock. | PLAN-77 (AC-IDA-77d) |
| `AC-TBH-78-override-aged.sql` | AC-TBH-78b: the emergency override of the class's own recommendation, its time and review deadline moved back by the hours the scenario names — the overrides' list marks it «تجاوزت مهلة المراجعة» | An override's deadline is real time (72 hours, stored on the override when it is used) and no interface dates an override into the past; the deadline's arithmetic at its exact hour is proved with an injected clock (Tbh078OverrideTests). | PLAN-78 (AC-TBH-78b) |

A fixture changes with its index entry (the hash), in the same commit. A new fixture needs a scenario that cannot be made through an
interface, its reason and its owner here; it is never a way to reset a state with `UPDATE`.
