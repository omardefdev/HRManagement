using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HRManagement.TestSupport;
using static HRManagement.TestSupport.AcceptanceSqlWriteGuard;

namespace HRManagement.UnitTests.Architecture;

/// <summary>
/// PLAN-65 (§2, G-QA-09, G-PAY-22, G-SEP-19, AC-V1-65d), PLAN-68 (D-68-4, AC-V1T-68d): an acceptance script proves behaviour
/// through the system's API, so it writes no SQL. It reads the PowerShell code of every <c>scripts/**/acceptance-*.ps1</c> (comment
/// lines and comment blocks left out, here-strings kept, because the SQL a script sends lives in them) and fails on an INSERT,
/// UPDATE, DELETE or TRUNCATE statement, unless
/// <list type="bullet">
/// <item>it writes into a temporary table the same SQL text created earlier (<c>create temp table</c>): nothing of the system is
/// written (PLAN-68);</item>
/// <item>or an <c>Open</c> entry of <c>tests/acceptance/sql-write-allowlist.json</c> names it by its file and the exact content of its
/// line (an Open entry that matches nothing fails too).</item>
/// </list>
/// A state that no interface makes on purpose is a named fixture of <c>tests/acceptance/fixtures/</c>, listed with its hash in the
/// fixtures' index and applied only by <c>scripts/acceptance-apply-fixture.ps1</c>: no other acceptance script reads a .sql file.
/// </summary>
public class AcceptanceScriptSqlWriteTests
{
    private const string AllowlistPath = "tests/acceptance/sql-write-allowlist.json";
    private const string ObligationsPath = "docs/qa/dated-obligations.json";
    private const string PlantedDir = "testdata/qa/false-evidence";
    private const string FixturesDir = "tests/acceptance/fixtures";
    private const string FixtureIndexPath = "tests/acceptance/fixtures/index.json";
    private const string FixtureRunner = "scripts/acceptance-apply-fixture.ps1";

    [Fact]
    public void Acceptance_scripts_write_no_sql_but_the_named_allowances()
    {
        var allowed = ReadAllowlist(Path.Combine(RepoPaths.Root, AllowlistPath));
        var writes = ScriptFiles().SelectMany(f => FindSqlWrites(Relative(f), global::System.IO.File.ReadAllText(f))).ToList();

        var unlisted = Unlisted(writes, allowed);
        Assert.True(unlisted.Count == 0,
            "An acceptance script writes SQL that tests/acceptance/sql-write-allowlist.json does not name. Make the state through the " +
            "system's API (or data unique to the run), or as a named fixture of tests/acceptance/fixtures applied by " +
            "scripts/acceptance-apply-fixture.ps1:\n" + string.Join('\n', unlisted));

        var stale = allowed
            .Where(a => a.IsOpen && !writes.Any(w => !w.IntoOwnTempTable && Matches(a, w)))
            .Select(a => $"{a.Id}: {a.File} '{a.Line}'")
            .ToList();
        Assert.True(stale.Count == 0, "An open allowance matches no SQL write any more; close it with its reason:\n" + string.Join('\n', stale));
    }

    [Fact]
    public void Every_allowance_has_a_reason_an_owner_and_a_registered_review_date()
    {
        var allowed = ReadAllowlist(Path.Combine(RepoPaths.Root, AllowlistPath));
        Assert.NotEmpty(allowed);
        Assert.Equal(allowed.Count, allowed.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count());
        foreach (var a in allowed)
        {
            Assert.False(string.IsNullOrWhiteSpace(a.Reason), $"{a.Id}: no reason");
            Assert.False(string.IsNullOrWhiteSpace(a.Owner), $"{a.Id}: no owner");
            Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", a.ReviewBy);
            Assert.Contains(a.Statement, new[] { "INSERT", "UPDATE", "DELETE", "TRUNCATE" });
            Assert.StartsWith("scripts/", a.File, StringComparison.Ordinal);
            Assert.Contains(a.Status, new[] { "Open", "Closed" });
            if (!a.IsOpen)
            {
                // A closed entry says when and why (D-68-4): the work that closed it, never a moved date.
                Assert.Matches(@"^\d{4}-\d{2}-\d{2}$", a.ClosedOn);
                Assert.False(string.IsNullOrWhiteSpace(a.ClosedReason), $"{a.Id}: closed with no reason");
            }
        }

        using var registry = JsonDocument.Parse(global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, ObligationsPath)));
        var obligation = registry.RootElement.GetProperty("obligations").EnumerateArray()
            .SingleOrDefault(o => o.GetProperty("file").GetString() == AllowlistPath);
        Assert.True(obligation.ValueKind == JsonValueKind.Object, $"{ObligationsPath} does not register {AllowlistPath}");
        Assert.Equal("entries[*]", obligation.GetProperty("selector").GetString());
        Assert.Equal("reviewBy", obligation.GetProperty("dateField").GetString());
        Assert.Equal("status", obligation.GetProperty("statusField").GetString());
        Assert.Contains("Closed", obligation.GetProperty("closedStatuses").EnumerateArray().Select(s => s.GetString()));
    }

    [Fact]
    public void The_payroll_scripts_stay_clean()
    {
        // PLAN-59 rewrote them on the API (CancelRun) and they may not come back with SQL. (PLAN-58's deleted fixture is held out by
        // scripts/pay058-validate.ps1, which also refuses any file that names it.)
        var payroll = ScriptFiles().Where(f => Path.GetFileName(f).StartsWith("acceptance-payroll", StringComparison.Ordinal)).ToList();
        Assert.NotEmpty(payroll);
        Assert.All(payroll, f => Assert.Empty(FindSqlWrites(Relative(f), global::System.IO.File.ReadAllText(f))));
    }

    [Fact]
    public void The_guard_is_red_on_the_planted_script()
    {
        // AC-V1-65d negative: a scenario script that resets a state with UPDATE, beside a comment and a block comment that
        // only mention SQL. The comments are not code; the UPDATE and the DELETE are.
        var planted = Path.Combine(RepoPaths.Root, PlantedDir, "acceptance-planted-sql-write.ps1.txt");
        var writes = FindSqlWrites("scripts/acceptance-planted-sql-write.ps1", global::System.IO.File.ReadAllText(planted));

        Assert.Equal(["UPDATE", "DELETE", "UPDATE"], writes.Select(w => w.Statement).ToArray());
        var allowed = ReadAllowlist(Path.Combine(RepoPaths.Root, AllowlistPath));
        Assert.All(writes, w => Assert.DoesNotContain(allowed, a => Matches(a, w)));
        Assert.Equal(3, Unlisted(writes, allowed).Count);
    }

    [Fact]
    public void The_guard_names_each_planted_write_outside_the_fixtures()
    {
        // AC-V1T-68d negative: an INSERT planted in a scenario script outside the fixtures folder, and three writes into temporary tables
        // the same SQL text does not own (created by another script, schema-qualified as a permanent table, created after the write).
        var planted = Path.Combine(RepoPaths.Root, PlantedDir, "acceptance-planted-sql-insert.ps1.txt");
        const string file = "scripts/acceptance-planted-sql-insert.ps1";
        var writes = FindSqlWrites(file, global::System.IO.File.ReadAllText(planted));

        Assert.Equal(["INSERT", "INSERT", "INSERT", "DELETE"], writes.Select(w => w.Statement).ToArray());
        Assert.All(writes, w => Assert.False(w.IntoOwnTempTable, $"{w.File}:{w.Line} was taken for a write into its own temporary table"));
        var unlisted = Unlisted(writes, ReadAllowlist(Path.Combine(RepoPaths.Root, AllowlistPath)));
        Assert.Equal(4, unlisted.Count);
        Assert.Contains($"{file}:10 INSERT: Invoke-Psql \"INSERT INTO `\"Employees`\" (`\"Id`\") VALUES ('$EmployeeId');\"", unlisted);
        Assert.Contains(unlisted, u => u.StartsWith($"{file}:14 INSERT: insert into acceptance_breakdown", StringComparison.Ordinal));
        Assert.Contains(unlisted, u => u.StartsWith($"{file}:20 INSERT: insert into public.acceptance_counts", StringComparison.Ordinal));
        Assert.Contains(unlisted, u => u.StartsWith($"{file}:25 DELETE: delete from acceptance_late", StringComparison.Ordinal));
    }

    [Fact]
    public void A_write_into_a_temporary_table_the_same_sql_text_created_is_not_a_system_write()
    {
        const string script = """
            $sql = @'
            create temp table acceptance_breakdown(table_name text, value text, row_count bigint);
            do $acceptance$
            begin
              execute format('insert into acceptance_breakdown select %L, %I::text, count(*)::bigint from %I', 'a', 'b', 'c');
            end
            $acceptance$;
            create temporary table if not exists "Acceptance_Refs"(kind text);
            insert into "Acceptance_Refs" values ('x');
            insert into acceptance_refs values ('y');
            truncate pg_temp.acceptance_breakdown;
            update "Employees" set "Notes" = '' where false;
            '@
            psql -c "create temp table t1(x int); delete from t1"
            psql -c "delete from t1"
            """;

        var writes = FindSqlWrites("scripts/acceptance-sample.ps1", script);

        Assert.Equal(
            [
                ("INSERT", 5, true),    // into its own temporary table, inside execute format(...)
                ("INSERT", 9, true),    // the quoted name as created
                ("INSERT", 10, false),  // acceptance_refs is not "Acceptance_Refs": another table
                ("TRUNCATE", 11, true), // pg_temp is the temporary schema
                ("UPDATE", 12, false),  // a system table in the same text
                ("DELETE", 14, true),   // created earlier on the same line, in the same command
                ("DELETE", 15, false),  // another command: the table of line 14 is not this text's
            ],
            writes.Select(w => (w.Statement, w.Line, w.IntoOwnTempTable)).ToArray());
    }

    [Fact]
    public void A_create_in_a_comment_or_a_literal_a_dropped_table_or_a_changed_search_path_makes_no_temporary_table()
    {
        // PLAN-68 review: each of these writes reaches a permanent table, though the text "creates" a temporary one of that name.
        const string script = """
            $a = @'
            -- create temp table "Employees"(x int);
            insert into "Employees" values (1);
            '@
            $b = @'
            /* create temp table "Employees"(x int); */
            insert into "Employees" values (2);
            '@
            $c = @'
            select 'create temp table "Employees"(x int)';
            insert into "Employees" values (3);
            '@
            $d = @'
            create temp table "Employees"(x int);
            drop table "Employees";
            insert into "Employees" values (4);
            '@
            $e = @'
            create temp table "Employees"(x int);
            set search_path = public, pg_temp;
            insert into "Employees" values (5);
            '@
            $f = @'
            create temp table t2(x int); -- a comment after the create
            select '--not a comment';
            insert into t2 values (6);
            '@
            """;

        var writes = FindSqlWrites("scripts/acceptance-sample.ps1", script);

        Assert.Equal(
            [("INSERT", 3, false), ("INSERT", 7, false), ("INSERT", 11, false), ("INSERT", 16, false), ("INSERT", 21, false), ("INSERT", 26, true)],
            writes.Select(w => (w.Statement, w.Line, w.IntoOwnTempTable)).ToArray());
    }

    [Fact]
    public void The_reader_finds_each_statement_shape_and_skips_comments()
    {
        const string script = """
            # UPDATE "Employees" SET nothing: a comment line
            <#
              DELETE FROM "X" in a block comment
            #>
            Invoke-PgNonQuery @"
            UPDATE "ReadModels"
            SET "LastFingerprint" = 'x'
            "@
            Invoke-PgNonQuery "UPDATE `"Employees`" SET `"TenantId`" = '1'"
            $sql = "insert into t values (1)"
            psql -c 'TRUNCATE TABLE "Runs"'
            psql -c "delete from x"
            # A here-string keeps a line that starts with #:
            $q = @'
            # not a comment inside a here-string
            delete from y
            '@
            find /tmp -name '*.dump' -delete
            Write-Host "the update of the set"
            """;

        var writes = FindSqlWrites("scripts/acceptance-sample.ps1", script);

        Assert.Equal(["UPDATE", "UPDATE", "INSERT", "TRUNCATE", "DELETE", "DELETE"], writes.Select(w => w.Statement).ToArray());
        Assert.Equal("UPDATE \"ReadModels\"", writes[0].Content);
        Assert.Equal(6, writes[0].Line);
        Assert.All(writes, w => Assert.False(w.IntoOwnTempTable));
    }

    [Fact]
    public void Every_fixture_is_indexed_with_its_hash_and_applied_only_by_the_runner()
    {
        using var index = JsonDocument.Parse(global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, FixtureIndexPath)));
        Assert.Equal(FixtureRunner, index.RootElement.GetProperty("runner").GetString());
        var entries = index.RootElement.GetProperty("fixtures").EnumerateArray().ToList();
        Assert.NotEmpty(entries);

        var onDisk = Directory.EnumerateFiles(Path.Combine(RepoPaths.Root, FixturesDir), "*", SearchOption.AllDirectories)
            .Select(Relative)
            .Where(f => !f.EndsWith("/index.json", StringComparison.Ordinal) && !f.EndsWith("/README.md", StringComparison.Ordinal))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();
        var listed = entries.Select(e => e.GetProperty("file").GetString()!).OrderBy(f => f, StringComparer.Ordinal).ToList();
        Assert.Equal(onDisk, listed);

        var readme = global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, FixturesDir, "README.md"));
        foreach (var entry in entries)
        {
            var name = entry.GetProperty("name").GetString()!;
            var file = entry.GetProperty("file").GetString()!;
            Assert.Equal($"{FixturesDir}/{name}.sql", file);
            Assert.Equal(entry.GetProperty("sha256").GetString(), FixtureSha(Path.Combine(RepoPaths.Root, file)));
            foreach (var field in new[] { "scenario", "database", "reason", "owner", "appliedBy" })
                Assert.False(string.IsNullOrWhiteSpace(entry.GetProperty(field).GetString()), $"{name}: no {field}");
            var variables = entry.GetProperty("variables").EnumerateArray().Select(v => v.GetString()!).ToList();
            Assert.NotEmpty(variables);
            var sql = global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, file));
            // Every value is a psql variable: each named one is used as :'name', and nothing else is interpolated.
            Assert.All(variables, v => Assert.Contains($":'{v}'", sql, StringComparison.Ordinal));
            Assert.Equal(variables.OrderBy(v => v, StringComparer.Ordinal),
                Regex.Matches(sql, @":'(\w+)'").Select(m => m.Groups[1].Value).Distinct().OrderBy(v => v, StringComparer.Ordinal));
            Assert.Contains($"`{name}.sql`", readme, StringComparison.Ordinal);

            var appliedBy = entry.GetProperty("appliedBy").GetString()!;
            var caller = global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, appliedBy));
            Assert.Contains("acceptance-apply-fixture.ps1", caller, StringComparison.Ordinal);
            Assert.Contains($"-Fixture \"{name}\"", caller, StringComparison.Ordinal);
        }

        // Only the runner reads a .sql file or the fixtures folder; the runner holds no SQL write of its own.
        var readers = ScriptFiles()
            .Where(f => Relative(f) != FixtureRunner)
            .Where(f =>
            {
                var code = global::System.IO.File.ReadAllText(f);
                return Regex.IsMatch(code, @"\.sql\b", RegexOptions.IgnoreCase) || code.Contains("tests/acceptance/fixtures", StringComparison.Ordinal);
            })
            .Select(Relative)
            .ToList();
        Assert.True(readers.Count == 0, "An acceptance script other than the fixture runner reads SQL from a file: " + string.Join(", ", readers));
        Assert.Empty(FindSqlWrites(FixtureRunner, global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, FixtureRunner))));
    }

    [Fact]
    public void The_runner_refuses_a_fixture_the_index_does_not_list_and_a_hash_that_differs()
    {
        var script = Path.Combine(RepoPaths.Root, FixtureRunner);
        // A listed fixture with its hash, given none of its variables: refused, naming the variables it takes.
        var (missing, missingOut, missingErr) = RepoScriptRunner.RunScript(script, "-Fixture AC-19-read-model-drift -CheckOnly", 120_000);
        Assert.NotEqual(0, missing);
        Assert.Contains("takes the variables [read_model_id, tenant_id]", missingOut + missingErr, StringComparison.Ordinal);

        var (unknown, unknownOut, unknownErr) = RepoScriptRunner.RunScript(script, "-Fixture AC-99-not-listed -CheckOnly", 120_000);
        Assert.NotEqual(0, unknown);
        Assert.Contains("'AC-99-not-listed' is not a fixture of", unknownOut + unknownErr, StringComparison.Ordinal);

        var temp = Path.Combine(Path.GetTempPath(), "plan68-fixture-index-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var tampered = global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, FixtureIndexPath))
                .Replace(FixtureSha(Path.Combine(RepoPaths.Root, FixturesDir, "AC-08-pre-migration-orphan.sql")), new string('0', 64), StringComparison.Ordinal);
            global::System.IO.File.WriteAllText(temp, tampered);
            var (changed, changedOut, changedErr) = RepoScriptRunner.RunScript(script,
                $"-Fixture AC-08-pre-migration-orphan -CheckOnly -Index \"{temp}\"", 120_000);
            Assert.NotEqual(0, changed);
            Assert.Contains("the index records " + new string('0', 64), changedOut + changedErr, StringComparison.Ordinal);
        }
        finally
        {
            global::System.IO.File.Delete(temp);
        }
    }

}
