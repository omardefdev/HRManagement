using System.Text.RegularExpressions;
using HRManagement.ServiceDefaults;
using HRManagement.ServiceDefaults.Tenancy;
using HRManagement.TestSupport;
using Microsoft.EntityFrameworkCore;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-69 (P-4): the pieces of the per-command agency that need no database — the async-local's frames (an agency, the public
/// scope, the innermost wins), which commands are data commands, which tables of a model are tenant tables, and the exclusion
/// list kept equal to TEN-002C's SQL. The behaviour on PostgreSQL is Ops069TenantPerCommandPostgresTests.
/// </summary>
public sealed class Ops069TenantSessionTests
{
    private static readonly Guid A = Guid.Parse("a0000001-0000-4000-8000-000000000069");
    private static readonly Guid B = Guid.Parse("b0000002-0000-4000-8000-000000000069");

    [Fact]
    public void Frames_nest_and_the_innermost_wins()
    {
        TenantIdFlow.Set(null);
        Assert.Null(TenantIdFlow.Get());
        Assert.False(TenantIdFlow.IsPublicScope);

        using (TenantIdFlow.Enter(A))
        {
            Assert.Equal(A, TenantIdFlow.Get());
            using (TenantIdFlow.EnterPublicScope())
            {
                Assert.True(TenantIdFlow.IsPublicScope);
                Assert.Null(TenantIdFlow.Get());
                Assert.Equal("", TenantSession.DesiredValue(null));
                using (TenantIdFlow.Enter(B))
                {
                    Assert.False(TenantIdFlow.IsPublicScope);
                    Assert.Equal(B.ToString("D"), TenantSession.DesiredValue(null));
                }

                Assert.True(TenantIdFlow.IsPublicScope);
            }

            Assert.Equal(A, TenantIdFlow.Get());
            Assert.Equal(A.ToString("D"), TenantSession.DesiredValue(null));
        }

        Assert.Null(TenantIdFlow.Get());
        Assert.Throws<ArgumentException>(() => TenantIdFlow.Enter(Guid.Empty));
    }

    [Fact]
    public void The_public_scope_clears_the_agency_even_for_a_caller_that_has_one()
    {
        var signedIn = new StubTenant(A);
        Assert.Equal(A.ToString("D"), TenantSession.DesiredValue(signedIn));
        using (TenantIdFlow.EnterPublicScope())
            Assert.Equal("", TenantSession.DesiredValue(signedIn));
    }

    [Theory]
    [InlineData("SELECT 1", true)]
    [InlineData("  select e.\"Id\" FROM \"Employees\" AS e", true)]
    [InlineData("-- tag\nINSERT INTO \"X\" VALUES (1)", true)]
    [InlineData("UPDATE \"X\" SET a = 1", true)]
    [InlineData("DELETE FROM \"X\"", true)]
    [InlineData("WITH c AS (SELECT 1) SELECT * FROM c", true)]
    [InlineData("(SELECT 1) UNION (SELECT 2)", true)]
    [InlineData("CREATE TABLE \"X\" (a int)", false)]
    [InlineData("ALTER TABLE \"X\" ENABLE ROW LEVEL SECURITY", false)]
    [InlineData("DO $$ BEGIN END $$", false)]
    [InlineData("SELECTED", false)]
    [InlineData("-- only a comment", false)]
    public void Only_data_commands_are_checked(string text, bool expected) =>
        Assert.Equal(expected, NpgsqlTenantSessionInterceptor.IsDataCommand(text));

    private sealed class Owned
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
    }

    private sealed class Global
    {
        public Guid Id { get; set; }
    }

    private sealed class ExcludedByName
    {
        public Guid Id { get; set; }
        public Guid TenantId { get; set; }
    }

    private sealed class ModelContext(DbContextOptions<ModelContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Owned>().ToTable("OwnedRows");
            modelBuilder.Entity<Global>().ToTable("GlobalRows");
            modelBuilder.Entity<ExcludedByName>().ToTable("AuditLogs");
        }
    }

    [Fact]
    public void The_tenant_tables_of_a_model_are_those_with_a_TenantId_column_and_not_excluded_by_name()
    {
        using var db = new ModelContext(new DbContextOptionsBuilder<ModelContext>()
            .UseNpgsql("Host=localhost;Database=unused").Options);
        Assert.Equal(["OwnedRows"], NpgsqlTenantSessionInterceptor.TenantTablesOf(db.Model));
    }

    [Fact]
    public void The_exclusion_list_is_the_one_of_TEN_002C_in_every_copy()
    {
        var expected = TenantRlsExclusions.Tables.OrderBy(t => t, StringComparer.Ordinal).ToArray();
        var sqlFile = global::System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, "scripts", "sql", "ten002c-harden-tenant-rls.sql"));
        foreach (var (name, text) in new[]
                 {
                     ("ten002c-harden-tenant-rls.sql", sqlFile),
                     ("TenantRlsMigrationHelper.HardenAllTenantIdTablesSql", TenantRlsMigrationHelper.HardenAllTenantIdTablesSql),
                     ("TenantRlsMigrationHelper.VerifyTenantRlsSql", TenantRlsMigrationHelper.VerifyTenantRlsSql)
                 })
        {
            var array = Regex.Match(text, @"(?:ARRAY\[|NOT IN \()(?<list>[^\]\)]*)[\]\)]", RegexOptions.Singleline);
            Assert.True(array.Success, name);
            var listed = Regex.Matches(array.Groups["list"].Value, "'([^']+)'").Select(m => m.Groups[1].Value)
                .OrderBy(t => t, StringComparer.Ordinal).ToArray();
            Assert.True(expected.SequenceEqual(listed), $"{name}: {string.Join(", ", listed)}");
            foreach (var prefix in TenantRlsExclusions.TablePrefixes)
                Assert.Contains($"NOT LIKE '{prefix}%'", text, StringComparison.Ordinal);
        }
    }

    private sealed class StubTenant(Guid tenantId) : HRManagement.SharedKernel.Tenancy.ITenantContext
    {
        public Guid? TenantId => tenantId;

        public bool IsPlatformOperator => false;

        public Guid RequireTenantId() => tenantId;
    }
}
